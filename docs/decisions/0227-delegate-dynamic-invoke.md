# 0227 · Delegate.DynamicInvoke over invocation lists

Status: accepted for #329 lane A (Stage 810, #232). Claude (lane A) wrote it. It builds on decision 0092 (multicast
delegates on the shared invocation list), decision 0217 (EventArgs tests) and decision 0221 (instruction and check
traps).

## Problem

`callvirt object System.Delegate::DynamicInvoke(object[])` was a located -2 (StackDepths' `DelegateAsClass`). A delegate
here is decision 0092's invocation list, not an instance of CoreLib's `Delegate` class, so CoreLib's body, which reflects
over the delegate type's `Invoke` method, cannot run. WinForms reaches it on startup paths:
- `Microsoft.Win32.SystemEvents.InvokeMarshaledCallbacks` @0x5B (`SystemEvents.InvokeOnEventsThread`, Stage 757);
- `SystemEventInvokeInfo.InvokeCallback` @0xC (every SystemEvents event raised through a subscriber's context);
- `Control.InvokeMarshaledCallbackDo` @0xEB (`Control.Invoke`/`BeginInvoke` with a non-EventHandler delegate).

## Decision

- The call lowers before LinkOperands to one record, `DynamicInvokeDelegate`: `[delegate, object[]] -> [object]`. The
  operand is the `object[]` vector. callvirt's null check runs first and raises NullReferenceException.
- The record calls the module's one helper, `(list, args, check) -> object`. It is written at module end, when every
  delegate key is known. It switches on entry 0's nominal type (0 for EventHandler, a key's ordinal + 1) and, for that
  type, does what `RuntimeMethodInfo.Invoke` does for the `Invoke` method:
  - `args.Length` (0 for null) must equal the arity. Otherwise it throws CoreLib's
    `TargetParameterCountException("Parameter count mismatch.")`, the CLR's `SR.Arg_ParmCnt`.
  - Each argument must be null or an instance of its parameter type, and never `Type.Missing`.
  - It calls every entry in order (decision 0092) and keeps the last result. A void delegate returns null.
  - A managed exception from the target is wrapped: `throw new TargetInvocationException(e)`. A fixed-tag exception whose
    CoreLib parameterless constructor is bound (Overflow, DivideByZero, IndexOutOfRange, NullReference: the ones whose
    default message is the CLR's) is built first, then wrapped.
- The argument checks run before any entry is called, and their exceptions are not wrapped, as on the CLR.
- Testable parameter types are `object` (no test), `string`, `EventArgs` (decision 0217's test, subclasses included) and
  class layouts (`ref.test` against the class heap, which every subclass extends). A reference result passes as eqref.

## What traps, and why

The helper never approximates. A trapping build names the call site's check trap (`"\0trapMethod"`, decision 0221's
check traps). A strict build traps unnamed, as C2's BufferScope check does. These cases trap:
- a delegate type with a value-type, interface, array or delegate parameter, or a value-type result: the CLR unboxes,
  widens primitives (`int` to `long`), converts enums and tests interfaces, none of which this helper does yet;
- an argument that is not an instance of its parameter type: the CLR either converts it or throws an ArgumentException
  naming both runtime types, which the helper cannot spell;
- `Type.Missing` (a `System.Reflection.Missing` instance) as an argument: the CLR substitutes a default value or throws;
- an escaping exception that has no object and no bound constructor (InvalidCast, Argument, ArgumentNull,
  ArgumentOutOfRange and SynchronizationLock carry details the parameterless constructor would lose).

Every DynamicInvoke call site registers one check trap in a trapping build. The trap report lists it, as it lists
BufferScope's pin check, but it fires only when a run reaches one of these cases.

## Lifetime

Like decision 0092's invoke helpers, the helper keeps the list and arguments in Wasm locals and doesn't publish them
as roots. The caller publishes its surviving stack prefix (the record is a collecting call). Only a weak handle or
finalizer could observe the difference, and the CLR's GC may also treat the delegate as dead after its last use.

## Verification

`npm run demo -- stage-810-delegate-dynamic-invoke` runs 15 kernels on the x86 CLR 10.0.10 and compares Node and Edge:
- 13 value kernels: Action through a `Delegate` value (SystemEvents' shape), a null argument array, EventHandler with
  `EventArgs.Empty` and a subclass, `Func<string, string>`, a custom class-parameter delegate, multicast order and last
  result, count mismatch (not wrapped), null arguments for parameters, a wrapped managed exception (inner type, inner
  message and the TargetInvocationException message), a wrapped NullReferenceException, and a null delegate;
- 2 `Trap*` kernels: `Action<int>` and a mismatched argument. The CLR converts or rejects these; the Wasm build must trap
  with a named check trap.

Stages 164, 181, 204 and 221 (the delegate stages) still match. Stage 757 now runs both posted SystemEvents callbacks,
and the x86 CLR and Edge both exit with 1101.

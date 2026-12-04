# 0228 · Activator.CreateInstance(Type) over published descriptors

Status: accepted for #329 lane A (Stage 815, #232 row #253). Claude (lane A) wrote it. It builds on the runtime
descriptor table (decisions 0110 and 0188), RuntimeGenericActivation's case table and decision 0221's check traps.

## Problem

WinForms' startup creates type converters and editors from Type values (`TypeDescriptor`,
`ReflectTypeDescriptionProvider.CreateInstance`) through `Activator.CreateInstance(Type)`. CoreLib's public overloads
call the internal `static object CreateInstance(Type type, bool nonPublic, bool wrapExceptions)`. Its body runs
`RuntimeType.CreateInstanceDefaultCtor` over the runtime's method table, and it trapped at @0xC
(`type.UnderlyingSystemType`). A Type value here is a canonical descriptor, so neither call can run.

## Decision

- The call to that internal method becomes one module function, `(type, nonPublic, wrapExceptions) -> object`, written
  at module end. It compares the argument with every published descriptor. For a concrete class with a parameterless
  constructor of any accessibility it:
  - checks that a non-public constructor has `nonPublic`, as RuntimeType's lookup does;
  - allocates the class (`struct.new_default`) and runs the constructor, keeping the new object on the root stack while
    it runs;
  - with `wrapExceptions`, wraps a managed exception from the constructor as `new TargetInvocationException(e)` using
    CoreLib's constructor; without it, rethrows the exception unchanged (`throw_ref`).
- Discovery publishes descriptors as it goes: typeof, attribute arguments and generic arguments. `Expand` runs in the
  same fixpoint as RuntimeGenericActivation's and registers each new case's constructor. It also adds the allocation,
  so virtual dispatch sees the class.
- A class whose descriptor only `GetType()` publishes gets no case. That table (RuntimeObjectTypes) is bound at module
  end. Making every allocated class activatable compiles every allocated class's parameterless constructor, which
  allocates more classes. In Stage 815's first measurement that closure exhausted the function table (-3 in
  `EqualityComparer<T>..ctor`).

## MissingMethodException

As on the CLR (`RuntimeType.CreateInstanceDefaultCtor`), CoreLib's `MissingMethodException(string)` is thrown, with the
CLR's message, for a published:
- abstract class: "Cannot dynamically create an instance of type 'N.T'. Reason: Cannot create an abstract class.";
- interface: "... Reason: Cannot create an instance of an interface.";
- class without a parameterless constructor: "... Reason: No parameterless constructor defined.";
- class whose parameterless constructor isn't public, without `nonPublic`: "No parameterless constructor defined for type
  'N.T'.".

The name is Type.FullName of the TypeDef: `Namespace.Name`, with `+` for nesting. A closed generic's FullName spells
assembly-qualified arguments, so that case traps instead.

The exception classes the module function builds (TargetInvocationException, MissingMethodException, and decision
0227's) are registered as allocations, so virtual dispatch includes their overrides. MissingMethodException overrides
`Message`; without the allocation, reading `e.Message` trapped.

## What traps

The function never guesses an object. In a trapping build it names the check trap of the first call site; a strict
build traps unnamed. It traps for:
- a null type, where the CLR throws ArgumentNullException;
- a descriptor without a case: a value type, where the CLR returns a boxed default; a finalizable class (its registration
  callback isn't bound); an array or primitive vector; a class only GetType() names; a closed generic that needs
  MissingMethodException;
- a wrapped constructor exception that has no object (a fixed tag).

## Verification

`npm run demo -- stage-815-runtime-activation` runs 14 kernels on the x86 CLR 10.0.10 and compares Node and Edge:
- 12 value kernels: a public constructor; a typeof-published class reached through `GetType()`; a non-public constructor
  with `nonPublic: true`; a closed generic; the result's type; a constructor exception wrapped in
  TargetInvocationException (inner type and message); and six MissingMethodException cases with a hash of the message
  (abstract, nested abstract, interface, no parameterless constructor, non-public without the flag, caught as
  MissingMemberException);
- 2 `Trap*` kernels: a value type and a class only `GetType()` names.

Stages 152, 350, 351 and 775 (finalization roots, equality comparers, runtime type casts and generic `new T()`) and
Stages 810 and 811 still match.

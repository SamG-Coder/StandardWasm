# 0156 · Static virtual interface members on a closed type argument

Status: proposed with Stage 504 (#329). Claude (lane H) wrote it on 2026-12-03. It extends the
constrained static calls of Stages 303 and 305 (`StaticInterfaceSlots`).

## Problem

Generic math calls a static interface member through the type parameter:
`constrained. !!T call INumber<!!T>::Min(!!T, !!T)`. The compiler specializes every generic body,
so `T` is always a closed type at the call. `StaticInterfaceSlots.Resolve` already selected the
closed type's MethodImpl for a **static abstract** slot, such as `IMinMaxValue<char>.MaxValue`.
It missed two cases that CoreLib's generic math depends on:

1. **Static virtual slots** (C# 11 `static virtual`) carry a default body and are not flagged
   abstract. The declaration check required `static | virtual | abstract` (0x450), so
   `INumber<T>.Min` and `Max` were rejected as -2 even when the closed type implements them
   explicitly, as `Int32` does.
2. **Default bodies.** `Char` does not re-implement `INumber<char>.Min`, so the CLR runs the
   interface's own default body with `TSelf = char`. `SearchValues.TryGetSingleRange<T>`
   (IL 0x33) starts from `T.MaxValue` and folds `T.Min` over a `char` span, which is lane B's
   SearchValues path.

## Decision

Resolution follows ECMA-335 II.12.2 for a closed constraint type:

- A slot qualifies if it is `static` and `virtual` (0x50), whether or not it is abstract.
- **The closed type's MethodImpl wins**, as before. This covers explicit and implicit C#
  implementations, because Roslyn emits a MethodImpl for both.
- **Otherwise, if the slot is static virtual**, the call binds to the declaring interface's own
  body. Its generic context is the closed interface instantiation, for example `INumber<char>`
  (registered by `BundleLayouts.RegisterClosedInterface`). That makes `TSelf` and every other
  interface argument concrete inside the body. The body is a direct call (`Register` with
  `allowVirtual`). No dispatch happens at run time.
- **Located -2 instead of a guess:**
  - A static abstract slot with no MethodImpl. Valid IL never produces this.
  - A slot that **another interface the closed type implements** re-implements, such as
    `static int IBase<TSelf>.M(...)` declared inside a derived interface. The CLR selects that
    more specific default. The compiler finds the type's interfaces from its InterfaceImpl rows,
    which list the full set, including for primitives such as `char` that have no object layout.
    It matches the override by name, conservatively. An interface it can't identify also counts
    as a possible override. CoreLib has no such override for `INumber<char>.Min` or `Max`.
- **Generic static virtual methods.** A member named through a MethodSpec, as in
  `constrained. TInteger call INumberBase<TInteger>::CreateTruncating<uint>`, resolves its slot
  from the MethodSpec's target with the method's generic arity. The slot and body signatures are
  compared closed over the call's method type arguments. The selected body's own generic
  constraints are checked, and it is registered as a generic method instance with those
  arguments. Constrained **instance** calls through a MethodSpec stay -2.
- **Interface bounds on other interfaces.** `BundleConstraints.ValidateInterface` used to accept
  only a self-referential bound (`TSelf : INumberBase<TSelf>`). A bound on another interface made
  the interface look like a class constraint, so every call through a generic parser struct
  failed. CoreLib's `IBinaryIntegerParseAndFormatInfo<TSelf>` has this shape, as does the
  fixture's `IDigitParser<TInteger> where TInteger : INumber<TInteger>`. Such a bound is now
  proven for the argument, and an unproven bound is a located -2.
- **Byref parameters in a slot.** A slot with `out TResult`, such as
  `TryConvertToTruncating<TResult>`, matches its body when both sides are byrefs to the same
  closed type. That completes `Int32.CreateTruncating<uint>`.
- **Narrow out-locals.** A `short` local whose address is taken, as in
  `Number.ParseBinaryInteger<char, short>` passing `out TInteger`, uses the packed 16-bit frame
  cell that main's #401 sweep added for 16-bit locals. `ldloc` sign-extends it. Stage 504
  covers it through a generic static abstract caller: writes, the sign-extended read-back, and
  wrap-around.
- **Family access.** A `protected static abstract` slot, such as CoreLib's
  `TryConvertToTruncating`, is callable from the same assembly. This and the nested-bound
  validation and generic span reads were folded in from lane A's `claude/329-parse-binary-integer`
  pass (58af7d81).
- Calls whose constraint isn't a closed TypeSpec stay -2 as before.

## Consequences

- `T.Min`, `T.Max` and other static virtual defaults on primitives and user types compile to a
  direct call, with no indirection.
- Selecting the most specific default among several interfaces is not implemented. Its
  diagnostic names the call site.
- **Where `int.Parse` now stops.**
  - On main it stopped at `Number.TryParseBinaryInteger` IL 0x2e, which was the interface-bound
    check.
  - With the bound fix it stopped at `TryParseBinaryIntegerStyle` IL 0x249, the generic
    `TInteger.CreateTruncating<uint>`.
  - With the generic static methods it stopped at `ldobj !!TChar` (IL 0x16), then at
    `Int32.CreateTruncating` IL 0x54. `short.Parse` stopped at `Number.ParseBinaryInteger` IL 0x3,
    the narrow out-local.
  - Both `int.Parse` and `short.Parse` now get through the whole binary-integer chain. They stop
    at `Number.TryStringToNumber`, a method-level -2 outside static dispatch.
- **Number formatting.** `uint.ToString()` compiles and matches the CLR through
  `Number.UInt32ToDecChars<char>` IL 0x6D, `constrained. TChar call IUtfChar<TChar>.CastFrom(uint)`.
  `int.ToString(IFormatProvider)` stops earlier, at `NumberBuffer.get_DigitsPtr`
  (`Unsafe.AsPointer<T>`), which is outside static dispatch.
- **Other stops, outside this change.**
  - `SearchValues.Create("aeiou")` stops at `Any1SearchValues<T,U>..ctor` IL 0x0f (`ldobj`).
  - A constrained instance `IEquatable<T>.Equals` on a primitive `T` remains unsupported.

## Verification

`npm run demo -- stage-504-static-virtual-math --no-rebuild` with `STANDARDWASM_COMPILER_PATH` set to a native
build of the compiler. The x86 CLR 10.0.10 is the oracle.

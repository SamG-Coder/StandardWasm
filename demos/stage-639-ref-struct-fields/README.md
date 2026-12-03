# Stage 639 · Ref struct fields

To run it, use `npm run demo -- stage-639-ref-struct-fields` on Windows. You need the .NET 10 SDK, the x86 runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

## The problem

WinForms' paint path disposes CsWin32 scopes, readonly ref structs over a device context. The WinForms discovery build (#232) trapped them at `ldarg.0; ldflda F`, taking a field of the ref struct's `this`:
- **As a receiver:** `SetBkModeScope.Dispose` @1 (`_hdc.IsNull`), with the same shape in `SetTextColorScope`, `SetBackgroundColorScope`, `SetTextAlignmentScope` and `SelectObjectScope`.
- **As an `in` argument:** `BeginPaintScope.Dispose` @23 (`EndPaint(HWND, in _paintStruct)`).
- **As the receiver of a mutating call:** `ThreadBlockingInfo.Scope.Dispose` @9 (G1b's site).

Value field projections (decision 0074's managed locations for value fields) excluded by-ref-like owners entirely. They also kept init-only fields outside their constructor off the path.

## What changed

- **By-ref-like owners:** a ref struct's field now projects like any value field when the address is `this`'s (`ldarg.0`) in the ref struct's own instance method and the receiver is the ordinary managed cell. These cases stay excluded and keep their diagnoses:
  - a native-scoped receiver (`ScopedNativeReceivers`), which keeps its own path;
  - a ref struct reached through another byref (Stage 214's static `Borrow(in Scope<T> owner)`);
  - an address converted to a native pointer (`conv.u`);
  - a span field.
- **Init-only fields:** the fields of a ref struct may be init-only. The projection is the field itself, not a copy, so a read or write through the address behaves as on the CLR. The CLR does not block a write through such an address either; ECMA-335 only makes that code unverifiable.

Class init-only fields are unchanged.

A constructor's own field address passed to a call (`BeginPaintScope`'s constructor passes `out _paintStruct`) is Stage 690's lend, because decision 0075 keeps constructor-frame addresses inside the frame.

## Checks

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return its value for each kernel:
- **`SetBkModeScope`'s shape:** a readonly field's computed getter, with a non-null and a null handle.
- **`BeginPaintScope.Dispose`'s shape:** a readonly field passed as an `in` argument.
- **`ThreadBlockingInfo.Scope.Dispose`'s shape:** a mutating call on a field, then a second Dispose that finds no owner.

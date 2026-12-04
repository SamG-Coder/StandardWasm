# Stage 690 · Constructor field borrows

To run it, use `npm run demo -- stage-690-constructor-field-borrows` on Windows. You need the .NET 10 SDK, the x86 runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

## The problem

In two places a value constructor passes the address of one of its own struct fields to a call:
- **BeginPaintScope:** WinForms' paint path opens a CsWin32 `BeginPaintScope`, whose constructor does `HDC = PInvoke.BeginPaint(hwnd, out _paintStruct)` (#232: `BeginPaintScope..ctor` @3).
- **ThreadBlockingInfo.Scope:** CoreLib's `ThreadBlockingInfo.Scope` constructor calls `_info.Push(...)` on its own field (G1b's site, `.ctor` @20).

Decision 0075 gives a value constructor a receiver-in, value-out ABI. `this` is a snapshot in the constructor's frame, and addresses of it may not leave the frame. So `ldarg.0; ldflda F` consumed by a call was -2.

## What changed

The constructor now lends the field (`BorrowConstructorField`, the same scheme as decision 0158's native-frame borrows):
1. The call gets a fresh managed cell holding F's current value.
2. When the call returns, the cell's value replaces F in the constructor's snapshot (`ValueFieldsWasm.Update`), before the result is stored.

This is exact:
- **No other alias:** F's address exists only in that cell. Decision 0075 already keeps every other address of `this` inside the frame, so nothing else can read or write F during the call.
- **Exceptions:** if the call throws out of the constructor, the receiver-in, value-out ABI discards the whole value, as with any other partial write in the constructor. A call inside a protected region or handler stays diagnosed (-2), because a handler in the constructor could observe F after the callee wrote the cell and threw.

The lend applies to struct-typed fields that are not explicit-layout or by-ref-like, in a constructor of an ordinary or ref struct. The address must flow straight-line into a direct call.

## Checks

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return its value for each kernel:
- **`BeginPaintScope`'s shape:** an `out` field, then read back as an `in` argument in Dispose (Stage 639).
- **`ThreadBlockingInfo.Scope`'s shape:** a receiver field whose mutation, including an object reference, is visible after construction.
- **Two lends:** two lends of one field with a read of it between them.
- **Diagnosis:** a lend inside a try region is diagnosed.

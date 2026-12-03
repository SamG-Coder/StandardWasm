# Stage 635 · Float locations

To run it, use `npm run demo -- stage-635-float-locations` on Windows. You need the .NET 10 SDK, the x86 runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

## The problem

The WinForms discovery build (#232) traps `System.Drawing.NumericsExtensions.Translate` at IL 0x01 because of how it updates a matrix in place:

```
ldarg.0; ldflda Matrix3x2::M31; dup; ldind.r4; …; stind.r4
```

The compiler had managed locations for int, long, native int, bool, byte, char, short and references, but none for `float` or `double`. It therefore reported -2 for these, all common in drawing code:
- the address of a float field of a struct reached through a `ref`;
- an `out float` local;
- a `ref double` local.

## What changed

`SingleLocation` and `DoubleLocation` (type codes 0x98 and 0x99) are managed locations, like `Int64Location`:
- **Struct fields:** a float or double field of a value type is a projected field location (`ValueFieldProjections`, helpers 12–15).
- **Locals and parameters:** a float or double local or parameter whose address is taken gets a one-element `f32[]` or `f64[]` cell. Every alias and every ordinary access share it.
  - This applies only where no existing lowering claims the address (`ValueOperands.LowerFrame`).
  - `&local` converted to a native pointer still goes to the native frame.
- **Loads and stores:** `ldind.r4`/`stind.r4` read and write a Single location, and `ldind.r8`/`stind.r8` a Double location.
  - A cell holds the exact IEEE value.
  - A store converts the CLI's F stack value to the cell's width exactly as the linear-memory path does: `f32.demote_f64` or `f64.promote_f32`.

The address of a float field of a class is still diagnosed (-2). Class fields are projected only for int, long, bool and native int, and the `RejectClassFloatField` kernel checks that this stays a diagnosis.

## Checks

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return its value for each kernel:
- **Struct fields through `ref`:** float and double compound assignments (`Grow(ref s, …)`).
- **`ref Matrix3x2`:** NumericsExtensions.Translate's exact body. The matrix and vector are built field by field, because Matrix3x2's and Vector2's constructors stop in CoreLib's Vector64 helpers, a separate stop.
- **Locals and parameters:** an `out float` local, a `ref double` local updated twice, a `ref float` parameter, and a float local with several aliases and ordinary accesses in between.
- **Struct in a class:** a struct field of a class passed by `ref` (`ref holder.Inner`).
- **Diagnosis:** a class's float field passed by `ref` reports -2.

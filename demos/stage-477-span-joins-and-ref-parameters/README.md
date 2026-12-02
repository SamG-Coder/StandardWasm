# Stage 477 · uint spans and 16-bit references

Run `npm run demo -- stage-477-span-joins-and-ref-parameters` on Windows with the .NET 10 SDK, the
x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from
the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

Part of the #401 sweep. Two CoreLib sites stopped reached methods in the Stage 117 census:

- **`DateTime.DateToTicks` IL 0x3E (19 methods).** It runs
  `ReadOnlySpan<uint> days = IsLeapYear(year) ? DaysToMonth366 : DaysToMonth365;`. Static-data
  spans of `int` and `long` were supported, but not of `uint`.
  - `ReadOnlySpan<uint>` now shares the `ReadOnlySpan<int>` representation: the same 4-byte
    elements, read with `ldind.u4` instead of `ldind.i4` (identical int32 stack bits).
  - Valid IL can't pass one span type where the other is expected without `MemoryMarshal.Cast`.
- **`CalendarData.LoadCalendarDataFromSystemCore` IL 0x24 (18 methods).** It calls
  `NormalizeCalendarId(ref calendarId, ref localeName)` on its own parameters, and `CalendarId` is
  a `ushort` enum. Managed references existed for 32- and 64-bit values, `char` locals, booleans
  and references.
  - `ref ushort`/`ref short` (and 16-bit enums), as a callee parameter and as `ldarga`/`ldloca` in
    the caller, now use the packed 16-bit cell.
  - `ushort` uses `CharacterLocation` (zero-extends), `short` uses `Int16Location` (sign-extends).
  - An ordinary load of a `short` local or parameter held in that cell is sign-extended.

The fixture is an ordinary net10.0 library:
- **DaysBefore, SpanJoinLoop:** the `DateToTicks` table join, over leap and common years.
- **NormalizeThroughRefs:** the `CalendarData` shape: `ref` to a `ushort` enum parameter and to a
  `string` parameter.
- **RefParameterString:** `ref string` parameters.
- **SignedShortRefs:** `ref short` and `ref` to a `short` enum, written negative in a callee.
- **UnsignedShortLocal:** `ref ushort` to a local, with wrap-around.
- **CoreLibTicks:** CoreLib's own `new DateTime(2024, 3, 1).Ticks`, through `DateToTicks`.

All seven match the x86 CLR in Edge. On main, the first three and `CoreLibTicks` were located -2.

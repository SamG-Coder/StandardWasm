# Stage 658 · Calendar initialization (TaiwanCalendar)

Run `npm run demo -- stage-658-calendar-eras` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and
Microsoft Edge. Pass `--release` to also compare Node. The runner reads
`artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

Lane G reported (#232) that in a decision 0180 trapping build, `TaiwanCalendar.GetYear`, `AddMonths` and
`GetDaysInMonth` threw a managed exception in Edge where the x86 CLR returns, and no trap fired. This
ordinary net10.0 library splits that work into steps:

- **DateParts:** `DateTime` fields only.
- **Gregorian:** `GregorianCalendar` year and month length.
- **Construct, Eras, Era, Year, Months, DaysInMonth:** the `TaiwanCalendar` steps.
- **Initializer:** reports the innermost exception's type.

Each case catches any exception and returns a code naming its type.

**Root cause: a host gap, not a miscompile.** Run as trapping builds in Edge without the ICU sidecar, the
Taiwan steps throw a `TypeInitializationException` whose inner exception is a `DllNotFoundException`
(`Initializer` returns -21). `GlobalizationMode` P/Invokes `System.Globalization.Native!LoadICU`. The host
builds that library's registry only from `platform.icu`, the ICU sidecar of decision 0123. A launch that
doesn't pass it, as the stage-74 launcher's `?prebuilt` path didn't, reports the library absent, so every
culture-sensitive static initializer fails. On the CLR, that library is part of the runtime.

- **Stub reporting ICU unavailable:** `LoadICU` returning 0 makes CoreLib fall back to NLS, which reaches
  `kernel32` locale data the host doesn't model.
- **Real sidecar** (Stage 336's `icu-sidecar.wasm` and the browser-wasm pack's `icudt.dat`): the exception
  is gone, and the cases reach an ordinary located trap at `MemoryMarshal.GetReference` [CoreLib 31676,
  IL_0000].

Strict builds stop earlier, and the runner checks those sites:

- **Gregorian:** stops at `Ordinal.EqualsIgnoreCase_Scalar` [CoreLib 14333, IL_000e].
- **The Taiwan steps:** stop at `String.IndexOf(char)`'s `ldflda _firstChar` [CoreLib 2678, IL_0001].

DateParts matches the CLR.

# Stage 650 · Direct Int64 receivers

[Stage 250](../stage-250-direct-int32-receiver/README.md) binds a direct call
to an authentic CoreLib `Int32` instance method to the managed Int32 cell that
the call's receiver address already is. This stage does the same for `Int64`
and `UInt64` with the existing Int64 cell (`Int64Location`). The original
CoreLib bodies read `this` only with `ldind.i8`, the one load that cell admits,
so the stack verifier checks the receiver, and the selected runtime supplies
the method body. A body that used its receiver any other way would stay a
located -2.

The WinForms discovery stop list (#232, lane G1) has
`JapaneseCalendar.CompareEraRanges` stopping at
`ldflda EraInfo::ticks; …; call Int64::CompareTo`. The fixture's `Era` mirrors
that shape.

The same .NET Standard fixture runs on the Windows x86 CLR and in Edge. It
covers these cases:

- a class field receiver (the CoreLib shape);
- signed and unsigned order at both limits and across the 32-bit boundary;
- `Equals` and `GetHashCode`;
- a live class-field alias written before the call;
- `ref` array elements;
- a boxed copy that keeps its value while the source local changes.

```sh
npm run demo -- stage-650-direct-int64-receiver
```

Results are written to `artifacts/stage-650-direct-int64-receiver/results.json`.

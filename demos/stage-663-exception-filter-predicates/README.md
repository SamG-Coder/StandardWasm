# Stage 663 · Exception filters that call a type-test predicate

Run `npm run demo -- stage-663-exception-filter-predicates` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

This is from lane C2 of #329. Creating a WinForms form reads `SystemFonts.DefaultFont`. Its font fallbacks (`DefaultFont`, `GetFontFromData`) catch font failures with:

```csharp
catch (Exception ex) when (!IsCriticalFontException(ex))
```

`IsCriticalFontException` is a static disjunction of six `is` tests (`ExternalException`, `ArgumentException`, `OutOfMemoryException`, `InvalidOperationException`, `NotImplementedException`, `FileNotFoundException`), negated. The compiler lowered only filters that inline such a disjunction, so both getters trapped at the filter. `ExceptionFilters.BindPredicate` now also accepts a filter that calls a static predicate of the same assembly whose body is such a disjunction, in either compiled form (with a decision local, or the `||` form). The negation in the predicate and the negation in the filter must cancel. The filter then accepts exactly the listed types, which the existing type-test dispatch lowers. It's exact because the predicate runs only `isinst`, which can't throw and has no side effects.

The fixture is an ordinary net10.0 library. The x86 CLR runs it, and Edge must return the same values:

- **`NegatedPredicate`:** `SystemFonts`' own shape over five failures. The listed types are caught by the filter, and the others reach an outer handler.
- **`PlainPredicate`:** a non-negated predicate in the filter.
- **`InlineSix`:** the same six types tested inline, the existing form, which must give the same results as the predicate.

- **`ComplementPredicate`:** `when (IsCritical(ex))` selects every exception except the listed types. This was a located -2 until Stage 691's filter formulas, which compile it as a conjunction of negated type tests.

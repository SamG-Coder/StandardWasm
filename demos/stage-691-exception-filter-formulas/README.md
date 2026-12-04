# Stage 691 · Exception filter formulas

To run it, use `npm run demo -- stage-691-exception-filter-formulas` on Windows. You need the .NET 10 SDK, the x86 runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

## The problem

WinForms' `Control.WmPaint` guards its paint handler with this filter:

```csharp
catch (Exception ex) when (!ex.IsCriticalException() || ex is …)
```

`IsCriticalException` is a chain of `is` tests on its argument. `ExceptionFilters` recognized only a plain disjunction (`e is A || e is B`), so the filter was -2, and every WM_PAINT would trap. The WinForms discovery list (#232) has six more filters of this kind.

## What changed

`ExceptionFilterFormulas` explores the filter's IL symbolically, path by path:
- **Values:** the exception, `isinst T` of it, null, integer constants, and type-test literals that may be negated. Those cover `cgt.un`/`ceq` against null or 0.
- **Branches:** a branch on a test forks the path, with the literal assumed true on one side and false on the other.
- **Calls:** a call to a static `bool M(Exception)` whose body uses only those operations is explored inline. Resolution goes through `AssemblyBundle.Resolve`, so the predicate may live in another assembly.
- **Result:** every path that reaches `endfilter` with a true value adds its assumptions as one term. The filter becomes a disjunction of conjunctions of `e is T` and `!(e is T)`.

Dispatch evaluates that formula on the caught object (`ref.test`, `i32.eqz`, `i32.and`, `i32.or`).

Fixed-tag exceptions (decision 0054) are each one exact CLR class, and a literal's catch mask says whether that class is a `T`. So the compiler evaluates the formula for each tag and keeps the tags it accepts.

**Why this is exact:** the CLR runs a filter in its first pass, before inner finally blocks run. A filter with no side effects, whose value depends only on the exception's type, cannot observe that order. Any other instruction keeps the filter -2, including a call that may have side effects, any store other than to the filter's own exception and decision locals, any loop, and a field read.

## Checks

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return its value for each kernel:
- **WmPaint's filter** with a user exception class in the critical list:
  - an argument exception: caught;
  - a thrown `NullReferenceException`: not caught;
  - a runtime null dereference (the fixed tag): not caught;
  - an `ObjectDisposedException`: caught, through `is InvalidOperationException`;
  - the user critical exception: not caught;
  - no exception.
- **A branched predicate**, `if … return true; if … return !(…); return false`: an argument exception, an out-of-range exception, a null-argument exception, and another type.
- **Diagnosis:** a filter that calls a method with a side effect stays -2.

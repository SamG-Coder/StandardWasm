# Stage 675 · Null location returns

`Utf16StringMarshaller.GetPinnableReference(string)` is `str is null ? ref Unsafe.NullRef<char>() : ref str.GetPinnableReference()`. LibraryImport stubs call it for every string argument, and it is on the WinForms startup path (first JIT #164 in G4's trace on #232). Its null branch compiles to `ldc.i4.0; conv.i; ret` in a method whose result is a `char&`. The verifier saw a native zero where a managed location was required, a located -2 at IL 0x0C.

When a proven native zero (`ldc.i4.0` followed directly by `conv.i`/`conv.u`, with no branch into the conversion) feeds `ret` in a method returning a managed location, it is now that location type's null (`NullManagedLocation`, the same record `Unsafe.NullRef<T>()` uses). The CLR returns a null reference, so this is exact.

This .NET 10 library checks a null string (a null reference, `Unsafe.IsNullRef`), a string (its first unit, via [Stage 679](../stage-679-string-first-char/README.md)) and an empty string (a non-null reference). All three match the x86 CLR in Edge.

```sh
npm run demo -- stage-675-null-location-returns
```

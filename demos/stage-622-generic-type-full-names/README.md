# Stage 622 · Generic type full names

Run `npm run demo -- stage-622-generic-type-full-names` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

`Type.FullName` of a generic type was not implemented (decision 0110). A strict build reported the first read as
-2. A trapping build (#573) recorded one trap per generic descriptor: 918 of them in the TaiwanCalendar build. They
fire often at run time, because exception messages, `ToString` and `ThrowHelper` paths read `GetType().FullName`.

`RuntimeTypeNames.AppendFullName` now formats it as the CLR does (#580):
- **Generic type definitions** have no parameter list: ``System.Collections.Generic.Dictionary`2``.
- **Closed generics** list each argument as `[ArgFullName, AssemblyDisplayName]`, recursively for nested arguments:
  ``System.Collections.Generic.List`1[[System.Int32, System.Private.CoreLib, Version=10.0.0.0, Culture=neutral, PublicKeyToken=7cec85d7bea7798e]]``.
- **The assembly display name** comes from the defining assembly's AssemblyDef: name, version, culture (`neutral`
  when empty) and `PublicKeyToken`. The token is the reversed last eight bytes of the public key's SHA-1
  (`StrongNames.TokenWords`), or `null` without a key. Primitives, `String` and `Object` come from CoreLib, and an
  array has its element's assembly.
- **Arrays** append `[]` to their element's FullName. Nested types use `+`.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle. Each kernel returns a hash of the
exact `FullName` text and its length, and Node and Edge must return the CLR's value. The cases:
- CoreLib generics with one and two arguments;
- a fixture generic over a CoreLib argument and over a fixture argument (`PublicKeyToken=null`);
- a generic over an array, an array of a generic, a generic nested in a generic argument, and a nested type of a
  generic;
- an open generic definition and a plain array;
- `GetType()` on a live generic instance, and a non-generic type.

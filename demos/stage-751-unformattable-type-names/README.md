# Stage 751 · Unformattable type names

Run `npm run demo -- stage-751-unformattable-type-names` on Windows with the .NET 10 SDK, the x86 runtime, Node and
Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

On the WinForms-compiles milestone branch (#614), with decision 0214 and Stage 750, the native trapping WinForms build
ended with -2 at System.Private.CoreLib MethodDef 9368 IL 0x0C. That is `ThrowHelper.ThrowObjectDisposedException`'s
`instance?.GetType().FullName`. Every Type descriptor in the module needs a FullName case. One of them is a generic
over `System.Reflection.Assembly`, an argument with no runtime identity
(`RuntimeTypeTokens.ReadClosedIdentity` gives -2).

`RuntimeTypeNames.Write` already gives an unformattable FullName a name trap (decision 0196), named by the type's
display text. That display text needs every argument too, so it also failed, and `Write` returned -2 for the whole
module. The non-FullName forms (`ToString()`, `Name`, `Namespace`) had a latent bug: they used a -2 from the formatter
as a literal length, and emitted an invalid module.

`Write` now falls back to the type's simple name (``List`1``), which needs no arguments. Every form gives an
unformattable descriptor a name trap whose message names the member:
"StandardWasm cannot format the FullName of the generic type 'List`1'". In a strict build the -2 stands. Nothing
approximates the name.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle:
- **`IntListFullName`** and **`AssemblyListSimpleName`** must match the CLR in Node and Edge. The second takes
  `List<Assembly>`'s `Name`, which formats.
- **`RejectAssemblyListFullName`** and **`RejectAssemblyListText`** must be -2 in a strict build. In a trapping build,
  each must yield a name trap for ``List`1``.

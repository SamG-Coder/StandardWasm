# Stage 558 · Init accessors

Run `npm run demo -- stage-558-init-accessors` on Windows with the .NET 10 SDK, the x86 .NET 10
runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last
`npm test`, or `STANDARDWASM_COMPILER_PATH`.

The WinForms trapping build (decision 0180, #232) stopped at status -6 in
`Windows.Win32.Foundation.HandleRef<T>::.ctor`, which calls its `init` setter `set_Wrapper`
through a MemberRef on the generic instance. A C# 9 `init` accessor returns
`modreq(System.Runtime.CompilerServices.IsExternalInit) void`. Two things failed:
- **Matching:** `BundleSignatures.Match` read the modifier as if it were a type, without its type
  token. The rest of the signature misaligned, so the identical MethodDef "was not found" (-6, an
  internal status that neither traps nor names a cause). Custom modifiers are now compared pairwise
  by kind, namespace and name (ECMA-335 II.23.2.7), so a modifier type need not be in the bundle.
- **Calling:** `SignatureTypes.Read` accepted only `modreq(InAttribute)` (a `ref readonly`
  return) as a return modifier, so every `init` setter was a -2. CoreLib's `IsExternalInit`
  before `void` is now read as plain `void`. The modifier only stops C# from calling the setter
  outside initialization, and the CLR runs it as an ordinary setter.

Cases, an ordinary net10.0 library:
- **ObjectInitializer:** `new Named { Count = 6, Label = "traps" }` matches the x86 CLR in Edge.
  On main it was a -2 at the `set_Count` call.
- **GenericStructSetter:** `new Handle<string>(41).Value`. The MemberRef now binds. The struct's
  `set_Value` writes through its receiver, which stays a located -2 at that body (decision 0049).
  On main it was -6.

# Stage 750 · Unrepresented generic arguments

Run `npm run demo -- stage-750-unrepresented-generic-arguments` on Windows with the .NET 10 SDK, the x86 runtime, Node
and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set
`STANDARDWASM_COMPILER_PATH`.

On the WinForms-compiles milestone branch (#614), the native trapping WinForms build compiled every reachable method,
and then ended with status -2 at `[module]`, with no location. That happened twice:
- **The class layout registry was full.** Decision 0214 raises it from 4096 to 12288 layouts, and WinForms uses
  8589.
- **`RuntimeGenericArguments.Write` failed the whole module.** It emits `Type.GetGenericArguments()` for every generic
  descriptor. One descriptor in the build has a `System.Reflection.Assembly` argument, which has no runtime descriptor
  (`RuntimeTypeTokens.ReadClosedIdentity` gives -2). `Write` returned that -2 from the middle of the module.

`Write` now binds all of a descriptor's arguments before emitting its branch. If one has no representation, the
descriptor gets no branch, and its `GetGenericArguments()` reaches the function's final `unreachable`. That was
already the documented outcome for an unrepresented descriptor. The trap is at run time, only where that descriptor's
arguments are read. Nothing approximates the missing argument.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and each kernel is compiled as its
own module:
- **`CoreLibArguments`** and **`MixedDescriptors`** must match the CLR in Node and Edge. The second one has
  `List<Assembly>`'s descriptor in the same module, which used to fail the build.
- **`TrapAssemblyArguments`** must compile, and it must trap when it reads `List<Assembly>`'s arguments.

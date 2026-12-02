# Stage 424 · Delegate target shapes from the WinForms census

Run `npm run demo -- stage-424-delegate-target-shapes` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

The Stage 117 census stopped at two `ldftn` delegate targets (located -2, "delegate target (ldftn)"):
- **`LowLevelLock..cctor`** (CoreLib, 21 reached methods): `new Func<object, bool>(SpinWaitTryAcquireCallback)`. A generic `Boolean` argument is stored as one unsigned byte, but a method signature reads `Boolean` as `I32`. So a `Func<…, bool>` shape never matched its target, and the same was true for every `bool`-returning lambda.
- **`PInvokeGdiPlus..cctor`** (System.Private.Windows.GdiPlus, 37 reached methods, the GDI+ startup initializer): a `DllImportResolver` lambda. The delegate's `Assembly` parameter, a reflection descriptor, had no delegate storage, so the delegate type had no shape.

`GeneralDelegates.CliStorage` now gives a `Boolean` generic argument the method-signature storage (`I32`, the CLI stack type of `Invoke`'s result either way). It also accepts reflection descriptors (`Type`, `Module`, `Assembly`), which the thunk transport erases like any class reference.

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Edge must return its values:
- **`LowLevelLockShape`:** the type initializer's `Func<object, bool>` over an open static method, called in a spin loop: acquire, contend, release, reacquire.
- **`BooleanFuncs`:** `Func<int, bool>`, `Func<object, bool>` and `Func<bool>` from cached lambdas and a static method.
- **`ResolverShape`:** a `DllImportResolver` invoked with a name, a null `Assembly` and both a present and an absent `DllImportSearchPath?`.
- **`GdiPlusInitializerShape`:** the `PInvokeGdiPlus` type-initializer shape, with the resolver lambda behind `!OperatingSystem.IsWindows()`. The fixture stores the resolver instead of passing it to `NativeLibrary.SetDllImportResolver`, whose `ConditionalWeakTable` path (`RuntimeHelpers.TryGetHashCode`, an InternalCall) is a separate located blocker.

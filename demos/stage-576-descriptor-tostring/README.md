# Stage 576 · Object.ToString on Type descriptors

Run `npm run demo -- stage-576-descriptor-tostring` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

The WinForms trapping build stopped at `Exception.GetClassName` IL 6 (#329, swarm G4):

```
ldarg.0
call     Exception::GetType      // returns the System.Type class
callvirt Object::ToString
```

Once the program widens runtime descriptors to the `System.Type` class (decision 0110), this `callvirt` is a virtual dispatch on a `Type` receiver. `VirtualDispatch.Expand` reported every such site as -2, because a descriptor has no slot bodies to select.

## Change

CoreLib's root `Object.ToString` is exempt from that guard. A descriptor answers it with its display text, as root `ToString` sites already do (decision 0053). That's the CLR's `RuntimeType.ToString`. The site keeps a flag, and `VirtualDispatch.Write` emits the existing descriptor arm before the class arms:
- The descriptor arm is `ref.test` on the Type descriptor heap, then `return_call` to the display text helper.
- Each allocated `Type` subclass still dispatches to its own override.

Every other slot on a descriptor receiver keeps its located -2. Lane G's decision 0180 makes those -2s trappable in trapping mode; that interface was agreed on #329.

## Fixture

An ordinary net10.0 library. It widens descriptors by storing them to `Type`-typed static fields. The x86 CLR runs it as the oracle, and Edge must return the same 5 values: each `ToString` text folded into a number.

| Kernel | Shape |
| --- | --- |
| `StaticFieldType` | `new Widget().GetType()` through a static field |
| `NestedArrayAndCoreTypes` | a nested class (`Outer+Inner`), `int[]` and `string` |
| `ExceptionClassName` | the census shape: `Exception.GetType().ToString()` directly and through a field |
| `NullTypeReceiver` | a null `Type` raises `NullReferenceException` at the `callvirt` |
| `ObjectView` | the same descriptor through an `object` view (root dispatch) and a `Type` view |

The baseline compiler (main `a5ea42bc`) reports `StaticFieldType` as -2 at its `callvirt`.

## Limits

- **`Type[]` static field.** Storing an array of descriptors to one (`stsfld Type[]`) is a separate located -2. The fixture uses individual fields.
- **Closed generic types.** Their display text follows decision 0110's text rules.

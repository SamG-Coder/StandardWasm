# Stage 775: generic new instances

C# compiles `new T()` to `Activator.CreateInstance<T>()`. This is a #232 startup row (first JIT #253):
`SafeHandleMarshaller<SafeRegistryHandle>.ManagedToUnmanagedOut`'s constructor calls it to create the registry handle.

For a reference T, the CLR allocates T through `RuntimeType.CreateInstanceOfT`, runs the public parameterless
constructor, and wraps any exception from that constructor in `TargetInvocationException`. Two pieces reproduce this:

- **FrameworkBodies** (decision 0219) replaces `CreateInstance<T>` in the .NET 10.0.10 x86 CoreLib with a body that
  keeps the same wrap around that one call.
- **DefaultActivation** lowers the call on `typeof(T)` to `newobj T::.ctor()`.

A value type, an abstract class, and a class without a public parameterless constructor all stay a located
diagnostic.

The cases cover:

- a plain class
- a closed generic class
- a direct `Activator.CreateInstance<T>()` call
- a finalizable class
- distinct instances
- a throwing constructor

The x86 CLR is the oracle, and the stage verifies in Edge:

```powershell
npm run demo -- stage-775-generic-new-instances --no-rebuild
```

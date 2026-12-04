# Stage 783 · Resource streams named by a type

Run `npm run demo -- stage-783-typed-resource-streams` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft
Edge. Build the compiler first, either with `npm test` or natively, and point `STANDARDWASM_COMPILER_PATH` at it.

From G4's startup trap list (#232): `System.Drawing.Icon(Type, string)` (#2592) opens its image with
`type.Module.Assembly.GetManifestResourceStream(type, name)`. Only the `(string)` overload was lowered (decision
0059's bound resource lookup). The `(Type, string)` overload compiled RuntimeAssembly's own body, which prefixes the
type's namespace and then calls the `(string)` overload through `Assembly`'s virtual slot, so dispatch had no
receiver to resolve and the body stopped.

- `ReflectionMembers` now recognizes the typed overload (`ResourceStreamTyped`). The call binds to
  RuntimeAssembly's `(Type, string)` body (`ResourceStreamOverloads.FindTyped`) on the descriptor receiver.
- Inside that body only, the `callvirt Assembly::GetManifestResourceStream(string)` on `this` links directly to the
  bound `(string)` override. RuntimeAssembly is sealed, so this is exactly the CLR's dispatch.
- Reading the stream reached `UnmanagedMemoryStream.ReadByte`, whose `Volatile.Read(ref _position)` takes the address
  of an `nuint` class field. `ValueFieldProjections` admitted only `nint` there. `nuint&` now shares the native-word
  location, as `uint&` shares `int&`'s (`SignatureTypes.LocationFromIdentity` already said so).

The kernels compile with run-time traps (decision 0180), as the WinForms startup does. CoreLib members that the
closure reaches but these kernels never run (Type's member filters, culture data) become traps. The runner checks
that neither RuntimeAssembly overload is one of them, and that Node and Edge return the x86 CLR's 5 results. The
results come from `Length * 1000 + ReadByte()` of the stream, or -1 for a missing name, plus an `nuint` field address
read through `Volatile.Read`.

Not covered here:

- `Stream.Read(byte[], int, int)` on the resource stream throws a managed exception in Wasm.
  `UnmanagedMemoryStream.ReadCore` also has a trap at IL 108 (SafeBuffer branch `SpanHelpers.Memmove`), which this
  stream never takes. This is a separate stop; `Icon(Stream)` reads its image this way.
- The address of a static `nuint` field is a separate -2.

# Stage 376 · Value construction inside try/finally

Run `npm run demo -- stage-376-protected-value-construction` on Windows with the .NET 10 SDK, the
x86 runtime, Node and Microsoft Edge. Build the self-hosted compiler with `npm test` first.

Roslyn constructs a struct local in place: `ldloca s; <arguments>; call S::.ctor`. Decision 0042
lowers that call with a receiver-in, value-out ABI, so the constructor's field writes reach the
local only when it returns. Inside a protected range, a constructor that throws part way leaves
its earlier writes in the CLR's local, and a handler in the same frame could see them. Until this
stage every such call inside any `try` was diagnosed. That diagnostic stopped the unchanged
WinForms app in `Control.CreateHandle`, where `using ThemingScope scope = new(...)` sits inside an
outer try/finally (#232, #271).

[Decision 0108](../../docs/decisions/0108-protected-value-construction.md) admits the call when no
handler can observe the difference. Every clause whose protected range contains the call must be a
finally, so the exception leaves the frame after the handlers run, and none of those handler
bodies may name the local. Calls covered by a catch or filter stay diagnosed.

The fixture is an ordinary .NET Standard 2.0 library with a second library for a scope struct from
another assembly. The x86 CLR runs it as the oracle, and Node and Edge must return its value for
every kernel:

- `using` of a same-assembly scope struct inside try/finally
- the same with a scope struct from the other assembly, like WinForms' `ThemingScope`
- in-place construction inside two nested finally clauses
- a constructor that writes one field and then throws inside try/finally. The finally runs, and the
  caller catches the `ArgumentException`.
- a finally that reads the local. Roslyn constructs into a temporary there, so this is the control
  for the existing `newobj` path.

`RejectConstructionInsideCatch` must be diagnosed (-2). A catch resumes the frame, so later code
could read the partly constructed local.

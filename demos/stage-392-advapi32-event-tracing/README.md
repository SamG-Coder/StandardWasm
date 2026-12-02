# Stage 392 · ADVAPI32 event tracing without sessions

Run `npm run demo -- stage-392-advapi32-event-tracing --no-rebuild` on Windows with the .NET 10
SDK, the x86 runtime and Microsoft Edge, after building the compiler. Use
`STANDARDWASM_COMPILER_PATH` to test a specific compiler. Evidence goes to
`artifacts/advapi32-event-tracing/run-*/results.json`.

Lane E of #329 (issue #274, decision 0118). CoreLib's `EventSource` registers ETW providers on
Windows through `EventRegister`, writes with `EventWriteTransfer`, sets provider traits with
`EventSetInformation`, keeps the thread's activity ID with `EventActivityIdControl`, and
unregisters. Their CoreLib signatures are blittable, or carry an enum that decision 0107 lowers,
so the typed thunk reaches `demos/stage-74-executable-entry/advapi-host.mjs`. The host behaves as
a Windows machine on which no trace session enables the provider.

The fixture is an ordinary .NET Standard 2.0 library. On the x86 CLR it calls the real advapi32
with a fresh provider GUID. Each case packs its fields into one `long`, like Stage 390:

| Case | What it checks |
| --- | --- |
| RegisterWriteUnregister | register = 0 with a nonzero `REGHANDLE`, a write with one data item = 0, unregister = 0 |
| WriteToClosedHandle | after unregistering: write, unregister and `EventSetInformation` = `ERROR_INVALID_HANDLE`; a write to handle 0 likewise |
| SetTraits | `EventProviderSetTraits` = 0; an undefined information class = `ERROR_NOT_SUPPORTED` |
| ActivityIds | the thread's ID starts as zero; `SET_ID` replaces it; `GET_SET_ID` swaps it |
| CreatedActivityIds | `CREATE_ID` gives fresh nonzero IDs without changing the thread's; `CREATE_SET_ID` returns the old one and makes a new one current |
| InvalidActivityControl | control codes 0 and 6 = `ERROR_INVALID_PARAMETER` |
| RegisterErrors | a null provider GUID or a null output handle = `ERROR_INVALID_PARAMETER` |

The runner first checks, without compiling, that information classes Windows defines but the host
doesn't model (`EventProviderBinaryTrackInfo`, `EventProviderSetReserved1`,
`EventProviderUseDescriptorType`) raise an explicit "is not modelled" error, and that
registrations belong to one launch.

# Stage 426 · Registry enumeration

Run `npm run demo -- stage-426-registry-enumeration --no-rebuild` on Windows with the .NET 10 SDK, the x86 runtime and
Microsoft Edge, after building the compiler. Use `STANDARDWASM_COMPILER_PATH` to test a specific compiler.

Lane E of #329 (decision 0153). `advapi-host.mjs` answers `RegEnumKeyExW`, `RegEnumValueW` and `RegQueryInfoKeyW` over
the launch's registry snapshot. CoreLib's `RegistryKey.GetSubKeyNames`, `GetValueNames`, `SubKeyCount` and
`ValueCount` reach them, and so does `TimeZoneInfo` when it lists the zones.

One `Cases.cs` runs in two places:
- **Windows (x86 CLR):** against a private application hive (`RegLoadAppKeyW` in a temporary file, deleted afterwards), so
  the user's registry is never touched. The oracle records the tree it built.
- **Edge:** against a launch snapshot built from that recorded tree, under `HKEY_CURRENT_USERSoftwareStandardWasmStage426`.

The tree has subkeys `Beta`, `alpha` and `Gamma`, created in that order, and the values `Zeta` (DWORD 7), `Alpha` ("one")
and `mid` ("x2y`).

| Case | Windows x86 result |
| --- | --- |
| `EnumerateKeys` | `alpha`, `Beta`, `Gamma`: sorted case-insensitively; index 3 is `ERROR_NO_MORE_ITEMS` (259) |
| `KeyEdges` | a 3-character name buffer gives `ERROR_MORE_DATA` (234), length unchanged; the last-write time is nonzero |
| `EnumerateValues` | `Zeta`, `Alpha`, `mid`, in creation order, with their types and data sizes |
| `ValueEdges` | past the end 259; a short name or data buffer 234, with the 8 bytes needed written back; a null data pointer gives 0 and the size |
| `KeyInfo` | 3 subkeys, longest 5 characters; 3 values, longest name 5 characters, longest data 8 bytes |

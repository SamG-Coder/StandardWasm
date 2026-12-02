# Stage 427 · File queries

Run `npm run demo -- stage-427-file-queries --no-rebuild` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge,
after building the compiler. Use `STANDARDWASM_COMPILER_PATH` to test a specific compiler.

Lane E of #329 (decision 0154). `file-host.mjs` answers `GetFileAttributesExW`, `FindFirstFileExW`, `FindNextFileW` and
`FindClose` in the launch's Win32 mount. CoreLib's `File`, `Directory` and `FileSystemInfo` call them; their census rank is
on #329. The oracle runs each case on the Windows x86 CLR in a fresh temp directory. Edge runs each case in a fresh launch
whose current directory is an empty mount directory. Every case creates its own files with `CreateFileW` and deletes them.

| Case | Windows x86 result |
| --- | --- |
| `Attributes` | a new file is `FILE_ATTRIBUTE_ARCHIVE` (0x20), with its size and set creation and write times (write ≥ creation); `.` is `FILE_ATTRIBUTE_DIRECTORY`; a missing file is error 2, a missing directory error 3 |
| `FindAll` | `*` lists `.`, `..`, then `a.txt`, `B.dat`, `c.txt` in upper-case order |
| `Patterns` | `*.txt` 2, `?.dat` 1, `*.*` 5 (with `.` and `..`), `A*` 2; `zz*` fails with error 2 |
| `FindData` | attributes, size, an empty short name, and the same write time as `GetFileAttributesExW`; past the end is error 18; `FindClose` of `INVALID_HANDLE_VALUE` is error 6 |

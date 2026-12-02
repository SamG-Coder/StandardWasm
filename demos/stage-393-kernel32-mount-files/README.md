# Stage 393 · KERNEL32 files in the launch mount

Run `npm run demo -- stage-393-kernel32-mount-files --no-rebuild` on Windows with the .NET 10 SDK,
the x86 runtime and Microsoft Edge, after building the compiler. Use `STANDARDWASM_COMPILER_PATH`
to test a specific compiler. Evidence goes to `artifacts/kernel32-mount-files/run-*/results.json`.

Lane E of #329 (issue #274, decision 0119). Unchanged `Application.EnableVisualStyles` falls back
to `ThemingScope.CreateActivationContext(Stream)`. That method copies the visual styles manifest
to a file in the temp directory with `FileStream`, creates an activation context from the file, and
deletes it. Earlier stages host the temp path, full and long paths, and `DeleteFileW` (Stages 194,
325, 360 and 363). This stage adds the file itself:

- `CreateFileW`, `WriteFile`, `ReadFile`, `GetFileType`, `FlushFileBuffers`,
  `GetFileInformationByHandleEx(FileStandardInfo)`, `SetFileInformationByHandle(FileEndOfFileInfo)`
  and CoreLib's `DeleteFileW`, with the declarations CoreLib's `FileStream` and `SafeFileHandle`
  use (`UInt16*` names, `FileShare`/`FileMode` enums through decision 0107, `NativeOverlapped*`).
- `demos/stage-74-executable-entry/file-host.mjs` keeps file bytes and open handles in the launch's
  Win32 mount (`long-path-host.mjs`). Open handles live in the shared kernel handle table, so any
  `CloseHandle` closes them. The USER32-era `DeleteFileW` binding now honors open handles too.

The fixture is an ordinary .NET Standard 2.0 library that uses relative names. On the x86 CLR the
oracle runs each case in a fresh temp directory with the real kernel32. Each Edge case is a fresh
launch whose mount's current directory is an empty temp directory. Cases pack their fields into
one `long`, like Stage 390:

| Case | What it checks |
| --- | --- |
| CreateAndWrite | `CREATE_NEW`, `GetFileType` = disk, writes at offsets 0 and 10 through an `OVERLAPPED` (zero-filled gap), size 13 |
| ReadBack | a read across the gap returns 7 bytes; a read at or past the end fails with `ERROR_HANDLE_EOF` (38) and 0 bytes |
| Dispositions | `OPEN_EXISTING` on a missing file = 2; `OPEN_ALWAYS` creates with error 0; `CREATE_NEW` on an existing file = 80; `OPEN_ALWAYS` and `CREATE_ALWAYS` on an existing file set 183; `CREATE_ALWAYS` truncates |
| Truncation | `TRUNCATE_EXISTING` without write access = 87; with it, it empties the file; on a missing file = 2 |
| Sharing | each open must allow the others' access and theirs must allow its access; otherwise 32 |
| DeleteWhileOpen | `DeleteFileW` on a file open without `FILE_SHARE_DELETE` = 32; with it, the name goes at once (reopening = 2) and the handle still writes |
| EndOfFileAndFlush | `FileEndOfFileInfo` extends and truncates; `FlushFileBuffers` through a read-only handle = 5 |
| AccessErrors | reading through a write-only handle and writing through a read-only one = 5; a closed handle = 6 |
| PathErrors | a missing parent directory = 3; a wildcard = 123; opening a directory = 5 |

The runner first checks, without compiling, that what the mount doesn't model raises an explicit
error: `FILE_FLAG_OVERLAPPED`, `FILE_FLAG_DELETE_ON_CLOSE`, directory opens and other information
classes. A launch without a Win32 filesystem has no files (`ERROR_NOT_SUPPORTED`, as Stage 325).

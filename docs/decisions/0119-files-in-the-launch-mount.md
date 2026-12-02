# 0119 · Files in the launch mount

Status: proposed by lane E of #329 (issue #274), Stage 393. It builds on decisions 0083 and 0107
(typed native imports, one-word values and enums), 0113 (platform services and the shared kernel
handle table) and the launch's Win32 mount (Stages 325, 360 and 363).

## Problem

Unchanged `Application.EnableVisualStyles` reaches `ThemingScope.CreateActivationContext(Stream)`.
That method writes the visual styles manifest to `Path.GetTempPath()` with `FileStream`, creates an
activation context from the file, and deletes it. The launch already resolves temp, full and long
paths and deletes files in a virtual Win32 mount. It could not create, write or read a file.
CoreLib's file declarations lower since decision 0107 admitted the `FileShare`/`FileMode` enums.

## Decision

- **The mount holds files.** A file node in the launch's mount (`long-path-host.mjs`) keeps its
  bytes and its open handles. The mount is launch-scoped, keyed by the memory 0 the launch lends
  (`launchMount`), so the USER32-era path bindings and the decision 0083 file registry
  (`file-host.mjs`) see the same files. Nothing leaves the launch: no browser storage and no
  machine files.
- **Handles are kernel handles.** An open file is an object in the shared kernel handle table.
  The table counts the handles that name an object, and when the last one closes, the file's open
  closes. So `CloseHandle` from any declaration, and handles made by `DuplicateHandle`, behave as
  on Windows.
- **Windows' rules, as Stage 393 records them:**
  - Dispositions and their last errors: 80, 183, 2, and 87 for `TRUNCATE_EXISTING` without write
    access.
  - Share-mode checks in both directions (32).
  - Access checks (5), and closed handles (6).
  - Writes past the end zero-fill the gap.
  - A synchronous read through an `OVERLAPPED` at or past the end fails with `ERROR_HANDLE_EOF`.
  - `DeleteFileW` is refused (32) while a handle lacks `FILE_SHARE_DELETE`. Otherwise the name goes
    at once and open handles keep the data (POSIX delete semantics, current Windows).
  - Opening a directory is 5, a missing parent 3, and a wildcard 123.
- **What isn't modelled is diagnosed:**
  - `FILE_FLAG_OVERLAPPED` (asynchronous I/O), `FILE_FLAG_DELETE_ON_CLOSE`, directory and reparse
    point opens, security descriptors and template files.
  - Information classes other than `FileStandardInfo` and `FileEndOfFileInfo`.

  Attribute and caching flags are accepted: with no disk and one thread, they change nothing the
  launch can observe. `AllocationSize` is the end of file rounded up to 4 KiB clusters, the NTFS
  default.

## Limitations

- The activation context made from the manifest file (`CreateActCtxW` with `lpSource`) is the next
  step. The dedicated `CreateActCtxW` binding (`activation-context.mjs`) handles only the
  module-resource form today.
- `SetFilePointerEx`, `GetFileSizeEx`, directory enumeration, file attributes and times are not
  registered. A reached call raises `EntryPointNotFoundException` (decision 0083).
- Files exist only for the launch's lifetime.

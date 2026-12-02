# 0154 · File queries in the launch mount

Status: proposed by lane E of #329, Stage 427. It extends the launch's Win32 mount (decision 0119, `file-host.mjs`).
`FindFirstFileExW` and `GetFileAttributesExW` (3,311 reverse dependents each) were the next unowned entries in the census
beyond the first idle.

## Decision

- **Timestamps.** A node the launch creates records its creation and last-write time (FILETIME of now), and `WriteFile`
  updates the last write. A node from the mount inventory takes the time the mount was indexed. Access times follow the
  last write.
- **Attributes.** A file is `FILE_ATTRIBUTE_ARCHIVE`, plus `READONLY` when the mount marks it read-only. A directory is
  `FILE_ATTRIBUTE_DIRECTORY`.
- **`GetFileAttributesExW`** answers `GetFileExInfoStandard`. Missing files and directories give Windows' errors 2 and 3.
- **Find.** `FindFirstFileExW` (standard or basic information level, name-match search) lists the directory's entries
  matching the last path component. In a directory that isn't a drive root, `.` and `..` come first. Then names follow in
  upper-case order, as NTFS returns them.
  - Patterns are case-insensitive: `*` matches any run of characters, `?` matches one, and `*.*` matches everything.
  - The mount generates no short names, so the alternate name is empty and no pattern matches through one.
  - No match is `ERROR_FILE_NOT_FOUND`.
  - `FindNextFileW` past the end is `ERROR_NO_MORE_FILES`.
  - `FindClose` releases the handle from the launch's kernel handle table.
- **Handles.** Windows dereferences a find handle, so a bogus handle is undefined behavior there (`ERROR_NOACCESS` in a probe).
  The launch answers `ERROR_INVALID_HANDLE` for any handle it didn't issue, which is what Windows gives for
  `INVALID_HANDLE_VALUE`.

## Not modelled (diagnosed)

Other information levels, other search operations or filters, and `FIND_FIRST_EX_CASE_SENSITIVE`.

## Verification

Stage 427's four cases match the x86 CLR in Edge. Stages 393, 394 and 254 still pass.

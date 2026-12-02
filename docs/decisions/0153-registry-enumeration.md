# 0153 · Registry enumeration

Status: proposed by lane E of #329, Stage 426. It extends the launch registry snapshot (decision 0113, `advapi-host.mjs`).
`RegEnumValueW` (4,162 reverse dependents in the census beyond the first idle) and `RegEnumKeyExW` (3,293) were the
largest unowned entries after the process environment (0152).

## Decision

- **Subkeys** enumerate sorted case-insensitively, as a hive stores them, whatever order the snapshot lists them in.
  Ancestor keys that the snapshot only implies are enumerated too.
- **Values** enumerate in snapshot order, which is the order they were created on Windows.
- **Buffers** follow Windows:
  - A name buffer that can't hold the name and its NUL gives `ERROR_MORE_DATA` and leaves the length unchanged.
  - A short data buffer gives `ERROR_MORE_DATA` with the size needed written back.
  - A null data pointer reports the size alone.
  - Past the last item is `ERROR_NO_MORE_ITEMS`.
- **`RegQueryInfoKeyW`** reports counts and the longest name (characters, without the NUL) and data (bytes). Keys have no
  class. Every key's last-write time is the time the launch took its snapshot. A security descriptor size isn't modelled
  and is diagnosed.

## Verification

The Windows x86 oracle builds the Stage 426 tree in a private application hive (`RegLoadAppKeyW`), never the user's registry,
and records the tree. Edge runs the same five cases against a snapshot built from that recording, and all five match.
Stages 390, 391 and 392 still pass.

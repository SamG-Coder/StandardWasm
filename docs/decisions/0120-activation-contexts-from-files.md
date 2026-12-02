# 0120 · Activation contexts from manifest files

Status: proposed by lane E of #329 (issue #274), Stage 394. It builds on decision 0119 (files in
the launch mount) and on the Stage 74 activation-context bindings.

## Problem

Unchanged `Application.EnableVisualStyles` builds its activation context with
`ThemingScope.CreateActivationContext(Stream)`. That method writes the visual styles manifest to a
temp file, calls `CreateActCtx` with only `cbSize` and `lpSource` set, and deletes the file. The
`CreateActCtxW` binding handled only the module-resource form (`ACTCTX_FLAG_RESOURCE_NAME_VALID |
ACTCTX_FLAG_HMODULE_VALID`), and returned `ERROR_INVALID_PARAMETER` for this one.

## Decision

- **The file form reads the launch mount.** With `dwFlags = 0`, `CreateActCtxW` does the following:
  1. Reads the `lpSource` path and resolves it against the launch's current directory.
  2. Looks it up in the same launch-scoped mount as decision 0119.
  3. Keeps the manifest text in the new context.

  Deleting or changing the file afterwards doesn't affect the context, which matches Stage 394
  against Windows. `win32-host.mjs` passes the launch's `win32FileSystem` to the
  activation-context host. `resource-host.mjs` provides that filesystem when the module imports
  `createActCtxW`.
- **Errors Windows was measured to give:**
  - a missing file: `ERROR_FILE_NOT_FOUND`
  - an empty file: `ERROR_FILE_INVALID`
  - bytes that are not XML: `ERROR_SXS_CANT_GEN_ACTCTX`

  Without a Win32 filesystem, the form fails with `ERROR_NOT_SUPPORTED`, like the other mount
  entries.
- **No side-by-side parser.** The host accepts a manifest whose root is
  `<assembly xmlns="urn:schemas-microsoft-com:asm.v1" manifestVersion="1.0">`. That covers WinForms'
  Common Controls 6 manifest. Any other XML, and a directory as `lpSource`, throws a host error
  instead of guessing Windows' parser result.

## Limitations

- The context records its manifest; nothing resolves the Common Controls 6 dependency yet. Which
  control and theme behavior an activated v6 context selects is lanes C and D's question
  (comctl32 version, `InitCommonControlsEx`, uxtheme).
- Other `ACTCTXW` forms (`lpAssemblyDirectory`, `lpApplicationName`, processor architecture or
  language flags) keep returning `ERROR_INVALID_PARAMETER`, as before.

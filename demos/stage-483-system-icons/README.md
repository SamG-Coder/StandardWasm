# Stage 483 · System icons and icon directories

Run `npm run demo -- stage-483-system-icons` on Windows with the .NET 10 SDK, the x86 runtime and
Microsoft Edge, after `npm test`.

Lane D2 of #329, #417, [decision 0139 part 2a](../../docs/decisions/0139-icons.md). Ordinary C#
kernels call user32's system-icon entries. They draw into memory DCs only (no window). The x86
CLR is the oracle, and all five kernels must match in Edge.

- `LoadIconW(NULL, IDI_*)` handles, shared identity and errors; `LoadImageW(NULL, …, LR_SHARED)`
  at every size, and without `LR_SHARED`; shared icons surviving `DestroyIcon`
- `GetIconInfo` color pixels and masks of all seven system icons
- `DrawIconEx` of every system icon at 32 pixels, at 16 pixels (the resource's own frame) and as
  `DI_MASK`
- `GdipCreateBitmapFromHICON` of a system icon
- `LookupIconIdFromDirectoryEx`/`LookupIconIdFromDirectory` across seven directory shapes, sizes
  0–256, `LR_MONOCHROME`, `LR_DEFAULTSIZE` and non-square requests

The browser's system icons come from `system-icons.json`, which `tools/SystemIconSnapshot`
captured on Windows 11.

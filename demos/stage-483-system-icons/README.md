# Stage 483 · System icons, module icons and icon directories

Run `npm run demo -- stage-483-system-icons` on Windows with the .NET 10 SDK, the x86 runtime and
Microsoft Edge, after `npm test`.

Lane D2 of #329, #417, [decision 0139 parts 2a and 2b](../../docs/decisions/0139-icons.md).
Ordinary C# kernels call user32's icon entries. They draw into memory DCs only (no window). The
x86 CLR is the oracle, and all 15 kernels must match in Edge. One, `ModuleIconResampling`,
expects the host's named error where Windows resamples.

- `LoadIconW(NULL, IDI_*)` handles, shared identity and errors; `LoadImageW(NULL, …, LR_SHARED)`
  at every size, and without `LR_SHARED`; shared icons surviving `DestroyIcon`
- `GetIconInfo` color pixels and masks of all seven system icons
- `DrawIconEx` of every system icon at 32 pixels, at 16 pixels (the resource's own frame) and as
  `DI_MASK`
- `GdipCreateBitmapFromHICON` of a system icon
- `LookupIconIdFromDirectoryEx`/`LookupIconIdFromDirectory` across seven directory shapes, sizes
  0–256, `LR_MONOCHROME`, `LR_DEFAULTSIZE` and non-square requests

- Part 2b, from the fixture's own Win32 resources (`IconResources.res`, written by
  `Fixture/make-icon-resources.mjs` from formulas and linked through `<Win32Resource>`):
  `LoadIconW`/`LoadImageW` with an `hInstance`. Covers shared and unshared handles, ids, names
  and `"#n"`, the image chosen by size and depth, language fallback, cursors and their hotspots,
  monochrome icons, missing-resource errors, `DrawIconEx` and `GdipCreateBitmapFromHICON`
- `LookupIconIdFromDirectoryEx`'s size-against-depth scores, with and without `LR_MONOCHROME`,
  and cursor directories

The browser's system icons come from `system-icons.json`, which `tools/SystemIconSnapshot`
captured on Windows 11.

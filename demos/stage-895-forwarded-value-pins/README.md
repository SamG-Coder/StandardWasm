# Stage 895 · Value pins through a plain forwarder

Lane D, #232, on the visual-styles paint path. `Windows.Win32.PInvoke.GetThemeColor` (System.Windows.Forms.Primitives,
MethodDef 0x060001EA) stayed -2 at IL_0002 on 3ebdfeab. It's on the path of VisualStyleRenderer.GetColor, which
themed controls use for their text and border colours.

CsWin32's friendly overload pins its `out COLORREF` and calls the pointer overload, which only forwards to the local
extern. Decision 0186's struct pin lends the pinned value to exactly one native call, through
`ScopedValuePins.ForwardingLeaf`. That check rejected this forwarder in three ways
([ScopedValuePins.cs](../../src/PortableCompiler/ScopedValuePins.cs)):

1. **Wrapper shape.** It accepted only CsWin32's `SetLastError = true` wrapper. GetThemeColor's is the plain form,
   `return LocalExternFunction(arguments);`. Both pass each argument once to one leaf, so a pin lent around either
   is lent around exactly the leaf's host call.
2. **Signature blobs.** It compared the wrapper's and the leaf's signature blob *offsets*. Roslyn emits separate
   blobs, so equal signatures can differ by offset. Blobs are now compared by content.
3. **Enum against int.** The wrapper takes the `uint` enum `THEME_PROPERTY_SYMBOL_ID`, and the extern takes `int`.
   The wrapper passes the argument with `ldarg`, unconverted. A wrapper parameter of an enum defined in the same image
   now matches a leaf parameter of the same integer width.

## Kernels (`Probe`, CsWin32's declarations reproduced in an ordinary library)

| Case | What it checks |
| --- | --- |
| `ButtonText` | TMT_TEXTCOLOR of a normal and a disabled push button, written by uxtheme through the pinned COLORREF |
| `ButtonBorder` | TMT_BORDERCOLOR, which the push button doesn't define: the HRESULT (0x80070490) |
| `MissingProperty` | TMT_GLOWCOLOR |

The x86 CLR calls the real uxtheme.dll. The runner builds `Probe.All` in trapping mode (decision 0180) and runs it in
Edge over the uxtheme host's recorded Aero theme, which must return the same value without reaching a trap.

```
npm run demo -- stage-895-forwarded-value-pins --no-rebuild
```

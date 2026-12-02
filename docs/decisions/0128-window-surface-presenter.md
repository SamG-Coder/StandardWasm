# 0128 · Window-surface presenter

Status: proposed (Claude, lane D of #329). Builds on decisions 0116 (GDI host and window DCs),
0115 (page hooks for WinForms trace replay) and lane C3's window manager.

The guest draws through GDI into one backing surface per top-level window (`window-surfaces.mjs`).
The presenter puts those surfaces on the page: z-ordered, positioned, and scaled to the display
without resampling.

## Split

| Module (`demos/stage-74-executable-entry/`) | Runs in | Owns |
| --- | --- | --- |
| `presenter.mjs` | the launch worker | Reading window state through the adapter below, sending scenes and transferred frames |
| `presenter-page.mjs` | the page | One element per top-level window, z-order, CSS geometry, the decision 0115 hooks |
| `gdi-host.mjs` | the launch worker | `onWindowDCReleased(listener)`: called when EndPaint or ReleaseDC releases a window DC |

Messages from worker to page:

- `{ presenter: { scene } }`: every top-level window, topmost first, as
  `{ hwnd, visible, outer, client }`. Rectangles are in screen device pixels.
- `{ presenter: { frame } }`: a window's surface as `{ hwnd, width, height, pixels }`, where
  `pixels` is a transferred ArrayBuffer of 0x00RRGGBB words.

## Window-manager adapter (lane C3)

Proposed on #329 for lane C3 to implement. Lane D only reads it.

```js
topLevelWindows()          // HWNDs, topmost first, shown or hidden
windowInfo(hwnd)           // { visible, outer, client } or undefined once destroyed
windowSurface(hwnd)        // display-context.mjs's existing surface lookup
onTopLevelChange(listener) // listener(hwnd, kind) after any change to the set, order, visibility or geometry
```

Paint completion is lane D's own signal: the GDI host's window-DC release. The presenter marks
that surface dirty, and `flush()` sends the dirty visible windows. A window that becomes visible
or changes surface size is sent whole together with the scene that shows it, so the page never
shows a window without its pixels.

## Pixels and DPI

Each canvas keeps the surface's size in device pixels. Only its CSS box is divided by
`devicePixelRatio`, and it uses `image-rendering: pixelated`. When positions are representable
at the ratio, each guest pixel is exactly one screen pixel. That always holds at 100%. At 150%,
screen coordinates must be multiples of 3 device pixels so that CSS coordinates are whole; the
window manager chooses positions.

The guest's DPI matches the page's because the launch derives `LOGPIXELSX` from
`devicePixelRatio` (display-context.mjs). The glyph and theme snapshots cover 96 and 144 DPI
(decisions 0117 and 0125).

The page draws no frame of its own. Non-client pixels are whatever the surface holds, and the
close button (`data-win32-close`) calls `onClose(hwnd)`; turning that into SC_CLOSE is the window
manager's job. Pointer and keyboard input travel the other way, through lane C3's input path.

## Verification

Stage 385 part 1 (`verify-presenter.mjs`) drives a real Worker with a fake adapter of exactly
this shape. At 100% and 150%, Edge full-page screenshots must equal the surfaces composited in
z-order, pixel for pixel, through six steps:

- three windows, one of them hidden
- restacking
- a move
- hiding one window and showing another
- a repaint through `onWindowDCReleased` and `flush`
- destruction

Each step also checks the `data-win32-client` boxes. A mutation (reversed z-order) fails the
check, with 13,320 differing pixels.

## Wiring

- **Worker side:** `resource-host.mjs` creates the presenter source when the launch's platform
  supplies `present(message, transfer)`. That is `launch-worker.mjs` posting to the page. The source
  reads lane C3's `createWindowManagerAdapter(windows)` and flushes from the GDI host's
  `onWindowDCReleased`.
- **Page side:** the intake page (`stage-73-executable-intake/web/intake-ui.mjs`) gives presenter
  messages to `createPresenterView(#screen)` before its own handling, so the decision 0115
  `data-win32-client` elements appear there.

Stage 385 part 2 (`verify-windows.mjs`) presents two visible popups that a C# guest paints through
`BeginPaint`, `FillRect` and `EndPaint` (Stage 420's `PaintGuest`). The windows go through
`resource-host.mjs` and the real adapter. They are painted, restacked by activation, moved,
repainted and destroyed, and at 100% and 150% every step's screenshot equals the surfaces
composited in z-order. Removing the `EndPaint` flush fails the check.

Destroying the active window while another visible window could take activation is a named limit
of the window host (lane C3), so part 2 destroys an inactive window.

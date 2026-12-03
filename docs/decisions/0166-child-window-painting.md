# 0166 · Child-window painting and clipping

Status: accepted for lane C3 of #329 (Claude), number assigned by the coordinator. Stage 520 is the evidence. It builds on decision 0116 (window DCs), the Stage 340 update regions, the Stage 442 show sequence, the Stage 494 child windows and decision 0170 (BUTTON and STATIC).

## Problem

A WinForms form is a top-level window with `WS_CLIPCHILDREN | WS_CLIPSIBLINGS`, and every control is a visible child. The browser host diagnosed each step of showing one:
- a `WS_VISIBLE` child created inside a shown window
- `InvalidateRect` on a window with children
- a client DC of a `WS_CLIPCHILDREN` window with visible children
- `WM_PAINT` of BUTTON and STATIC
- `DefWindowProc(WM_ERASEBKGND)` with a class brush

## Decision

The host models Windows' rules as Stage 520 recorded them. The recording used shown windows on a private `CreateDesktop` desktop, so nothing appeared on the input desktop.

- **Regions in one coordinate system.** `window-clipping.mjs` computes, in screen coordinates (window rectangles are stored there for children too):
  - a window's visible region: its window rectangle clipped by each ancestor's client area, less the higher visible siblings at each level of the chain that has `WS_CLIPSIBLINGS`
  - its client DC region: the client area, less visible children under `WS_CLIPCHILDREN`
  - for a `CS_PARENTDC` class, the parent's clipped client area, as `DCX_PARENTCLIP` documents

  `window-surfaces.mjs` hands this region to lane D's `acquireWindowDC`, intersected with the update region for `BeginPaint`.
- **Update regions** (`window-paint.mjs`) stay per window in client coordinates.
  - Invalidation descends to visible children under the area, unless the window clips its children. A clipping window's own region also leaves its children out.
  - A child reached through its parent always erases and gets `WM_NCPAINT`: wParam 1 when its whole window rectangle is invalid, otherwise a GDI region the host creates and deletes after the message.
  - `BeginPaint` reports the bounding box of the update region intersected with the DC region as `rcPaint`. It skips `WM_ERASEBKGND` when that intersection is empty.
  - `ValidateRect` descends the same way.
- **Paint order.** The host keeps the existing top-level rule (the newest dirty tree). Within a tree it walks pre-order: the window first, then children top of the z-order first.
- **Showing and hiding** (`window-show.mjs` calls the painter between `WM_WINDOWPOSCHANGING` and `WM_WINDOWPOSCHANGED`):
  - **A top-level window shown on the screen** is invalidated whole, frame included, with its children, then painted synchronously.
  - **A child that appears or disappears** has the area it covers invalidated in its parent and the parent's other children. A child that appears is invalidated whole as well. The parent is then painted synchronously.
  - **The synchronous pass** sends the pending `WM_NCPAINT` and `WM_ERASEBKGND`. It descends to children only under a `WS_CLIPCHILDREN` parent (RDW_ERASENOW). An unclipped parent paints under its children later, so they erase in their own `BeginPaint`.
  - Top-level windows parked off the screen (Stage 442's recordings) still paint nothing.
- **Creation and destruction.**
  - A `WS_VISIBLE` child of a shown window is created without `WS_VISIBLE` and shown after `WM_CREATE` and `WM_SHOWWINDOW` by the ShowWindow sequence (`0x57`).
  - `DestroyWindow` hides a visible window before `WM_DESTROY`: `ShowWindow(SW_HIDE)` for a child, after `WM_PARENTNOTIFY`; `SWP_HIDEWINDOW` without `WM_SHOWWINDOW` for a top-level window.
- **Framed windows on their first show.** `DefWindowProc(WM_NCPAINT)` asks for the icons once (`WM_GETICON` 2, 0, 1), as the first hit test already did. The show posts `WM_DWMNCRENDERINGCHANGED(TRUE)`, whose default answer is 0.
- **Defaults.**
  - `DefWindowProc(WM_ERASEBKGND)` fills the DC's clip region with the class brush and answers 1.
  - `WM_PRINTCLIENT` still draws nothing and answers 0.
  - BUTTON (push buttons) and STATIC paint `WM_PAINT` with decision 0170's painters on the `BeginPaint` DC. The parent messages are the same as for `WM_PRINTCLIENT`.
- **Borderless popups** may carry `WS_CLIPCHILDREN | WS_CLIPSIBLINGS`.

## Still diagnosed

- `SetWindowPos` that moves or sizes a visible child, which would need to repaint the uncovered area.
- `WM_PAINT` of other BUTTON types.
- Top-level z-order changes, and paint order among several dirty trees after activation.
- A partial `WM_NCPAINT` region in a launch without the GDI host.

## Evidence

Stage 520: 145 operations on Windows x86 (.NET 10.0.10, Windows 10.0.26300) match in Edge:
- every message of the guest classes, with `PAINTSTRUCT` and `WINDOWPOS`
- every message the pump retrieves
- `GetUpdateRect`
- 17 client captures through `GetDC` and `BitBlt`, all pixel-exact (8 compared pixel by pixel, the rest by hash), of a WinForms-styled popup, a popup with overlapping clipped and unclipped panels, and a framed form, each with a themed button and a label where present

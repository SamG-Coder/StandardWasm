# Stage 385 · Window presenter

Run `npm run demo -- stage-385-window-presenter` with Microsoft Edge installed. No Windows
desktop UI is involved.

The presenter (decision 0128) shows each top-level window's GDI surface on the page:

- `presenter.mjs` runs in the launch worker. It reads window state through the adapter proposed
  to lane C3 and posts scenes and transferred frames.
- `presenter-page.mjs` gives each visible top-level window a z-ordered, positioned canvas sized
  in device pixels, with the decision 0115 `data-win32-client` and `data-win32-close` hooks.

**Part 1** (`verify-presenter.mjs`) runs a real Worker with a fake adapter in Edge at 100% and
150% device scale. After each of six steps, a full-page screenshot must equal the surfaces
composited in z-order over the white page, pixel for pixel. The steps cover:

- creation, including a hidden window
- restacking
- a move
- hiding one window and showing another
- a repaint through the GDI host's window-DC release
- destruction

Each step also checks the client-element boxes.

**Part 2** (`verify-windows.mjs`) presents real windows. Two visible popups live in the launch's
window state and are presented through `resource-host.mjs` (`platform.present`) and lane C3's
adapter (`window-adapter.mjs`, #408). The C# guest from Stage 420 (`BeginPaint`, `FillRect`,
`EndPaint`) paints them, and frames reach the page only through the GDI host's `EndPaint` hook.
After each step, the Edge screenshot must equal the windows' surfaces composited in z-order, at
100% and 150%. The steps are: painting both windows, restacking by activation, a move, a repaint
and destruction. If the `EndPaint` flush is removed, the check fails at the first step.

`verify.mjs` runs both parts. The intake page (Stage 73) shows a launch's windows in `#screen`.

# Stage 387 · DrawThemeParentBackground

Run `npm run demo -- stage-387-theme-parent-background`. You need Windows with the .NET 10 SDK
and Microsoft Edge.

WinForms draws a transparent control's background by asking its parent to paint into the
control's DC, through `uxtheme!DrawThemeParentBackground`. A Windows oracle measures what Windows
does. It uses a hidden parent window and its child, never shown, and records:

- the messages the parent receives;
- the DC's viewport origin and clip box during each message;
- the result and the DC state afterwards.

**What Windows does:**

- **Within `SaveDC`/`RestoreDC`:**
  - The rectangle, given in child client coordinates, is intersected into the clip.
  - The viewport origin moves by minus the child client's offset in the parent's client area.
- **Messages:** the parent gets `WM_ERASEBKGND(hdc, 0)` and then always
  `WM_PRINTCLIENT(hdc, PRF_CLIENT)`.
- **Results:** a top-level window gets `S_OK` and no messages; a null window gets `E_HANDLE`.

Edge runs `uxtheme-host.mjs` over the GDI host and lane C3's window state on the same hierarchy,
and must record the same for every scenario. If the `WM_PRINTCLIENT` send is removed, the check
fails.

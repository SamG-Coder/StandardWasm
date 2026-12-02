# Stage 444 · The presenter's window-manager adapter

Run `npm run demo -- stage-444-window-adapter` on Windows with Microsoft Edge.

Part of #329 lane C (lane C3). Lane D's presenter (#384, decision 0128) reads windows through a read-only adapter, and lane C3 ACKed its shape on #329. `demos/stage-74-executable-entry/window-adapter.mjs` exports `createWindowManagerAdapter(windows)`:

| Function | Returns |
| --- | --- |
| `topLevelWindows()` | Top-level HWNDs (WS_CHILD clear, not message-only), topmost first, shown or hidden. A new window starts on top. |
| `windowInfo(hwnd)` | `{ visible, outer, client }`. Rectangles are `[l, t, r, b]` in the guest's screen coordinates, which are the device pixels of the launch's virtual display. `visible` is `IsWindowVisible`. It's `undefined` once the window is destroyed. |
| `windowSurface(hwnd)` | The top-level window's backing surface, the one the client DCs draw on. `window-surfaces.mjs` now keeps one shared set per launch (`sharedWindowSurfaces`). |
| `onTopLevelChange(listener)` | Calls `listener(hwnd, kind)` synchronously after a top-level `create`, `destroy`, `move` or `size` (a client-only change reports `size`). `show`, `hide` and `zorder` follow with ShowWindow and activation (#397, #394). Returns the unsubscribe function. |

`window-state.mjs` keeps the z-order and the listeners. `notifyTopLevelChange(hwnd, kind)` is the hook the ShowWindow and activation modules call.

Edge checks the contract on the window state:
- the order, with children and message-only windows excluded
- move and size notifications, with none for an unchanged rectangle
- the `windowInfo` rectangles and visibility
- that the surface is the one a client DC drew on
- destroy and unsubscribe

This is host-only plumbing with no compiler capability, so there is no Windows oracle. The stages that exercise the same window state with Windows oracles (370–374, 420, 309, 310 and the rest) still pass.

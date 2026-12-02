# Stage 445 · Non-client clicks and drags

Run `npm run demo -- stage-445-nonclient-tracking` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge, with a self-hosted or natively built compiler (`STANDARDWASM_COMPILER_PATH`).

Part of #329 lane C (lane C3), [decision 0134](../../docs/decisions/0134-move-size-tracking-mode.md). It covers what happens when the window frame is clicked or dragged: moving by the caption, sizing by the edges and corners, and the caption buttons. Windows runs these as modal loops inside `DefWindowProcW`. The browser host runs them as a **tracking mode** instead, and #420 tracks true modal semantics.

## Recorded on Windows

The Windows results are checked in as `oracle.json`, so a routine run opens no windows. To re-record on Windows x86, run with `STANDARDWASM_RECORD_ORACLE=1`. The recording uses two hidden windows at (-32000, -32000): a `WS_OVERLAPPEDWINDOW` and a fixed caption. Edge replays the 60 operations.

`DefWindowProcW` answers 0 and changes nothing for:
- `WM_ENTERSIZEMOVE`, `WM_EXITSIZEMOVE` and `WM_CAPTURECHANGED`
- `WM_MOVING` and `WM_SIZING` for all 8 edges (the RECT is left as is)
- `WM_GETMINMAXINFO` (the proposed MINMAXINFO is kept)
- `WM_NCMOUSEMOVE` and `WM_NCLBUTTONUP` for seven hit codes, and `WM_NCRBUTTONUP` for three

`WM_NCRBUTTONUP` sends no `WM_CONTEXTMENU` for a hidden window.

The recording procedures answer `WM_SYSCOMMAND` and `WM_CONTEXTMENU` themselves, so no loop or menu ever starts. Non-client button-down and double-click messages are never sent. On the caption and edges, `DefWindowProcW` waits on real input to tell a click from a drag. A first recording attempt waited until its timeout killed it, and the live loop would move, clip or capture the owner's real cursor. Every recording run has a hard 30-second limit.

## Documented, not recorded

How a press becomes a loop, and the loop's message order, follow Microsoft's documentation. Edge checks them with real Playwright input on a shown 300×200 `WS_OVERLAPPEDWINDOW`, in 10 steps:
- **Caption press.** `WM_NCLBUTTONDOWN(HTCAPTION)` activates the window, because `WM_MOUSEACTIVATE` answered `MA_NOACTIVATE` (recorded, Stage 440). It then sends `WM_SYSCOMMAND(SC_MOVE | HTCAPTION)`, which starts the loop: `WM_ENTERSIZEMOVE` and capture.
- **Move steps.** Each pointer move sends `WM_MOVING`, then SetWindowPos (`WM_WINDOWPOSCHANGING` 0x15, `WM_WINDOWPOSCHANGED` 0x815, `WM_MOVE`). The window ends 50 pixels down and right.
- **Release.** `WM_CAPTURECHANGED`, then `WM_EXITSIZEMOVE`.
- **Corner press.** `SC_SIZE | WMSZ_BOTTOMRIGHT`, `WM_ENTERSIZEMOVE`, then `WM_GETMINMAXINFO` for the track limits.
- **Size steps.** `WM_SIZING`, then SetWindowPos (`WM_WINDOWPOSCHANGING`, `WM_NCCALCSIZE`, `WM_NCPAINT`, `WM_WINDOWPOSCHANGED`, `WM_SIZE`). A drag below the minimum track size clamps to 136×39.
- **Close box.** The box is tracked with capture. Releasing over it releases capture and sends `SC_CLOSE`, then `WM_CLOSE` destroys the window (Stage 443).
- **Deviation report.** The deviation is reported once per launch as a console warning. `configureModalLoops(windows, { strict: true })` makes the loop throw instead, and Edge checks both.

During the loop, mouse input belongs to the loop, and the window gets no mouse messages. SetWindowPos on a shown top-level window now repaints its frame and invalidates its client when the size changes. The host invalidates the whole client, a superset of what Windows exposes.

## Not covered yet

Each of these is an explicit host diagnostic until covered:
- The keyboard move/size loop (`SC_MOVE`/`SC_SIZE` without the left button down, and Esc during a drag).
- The system menu (`HTSYSMENU` press, `WM_CONTEXTMENU` on the caption).
- Minimize and maximize: `SC_MINIMIZE`, `SC_MAXIMIZE` and `SC_RESTORE`, reached from the boxes and from a caption double click.
- Moving or sizing a visible child window.
- The pressed and hover look of caption boxes.

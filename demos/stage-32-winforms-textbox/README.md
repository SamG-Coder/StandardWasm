# Stage 32 · WinForms text entry

Run from the repository root.

    npm run demo -- stage-32-winforms-textbox

Open the printed local URL and type into Name. The WebGPU preview shows Hello, followed by the current value. Clear empties the input and returns focus to it. To run the native Windows form, use:

    dotnet run -c Release --project demos/stage-32-winforms-textbox/Desktop

Both hosts use the same C# profile model and TextChanged and Click subscriptions. Windows uses WinForms controls. The browser uses a standard single-line input for editing, selection and keyboard behavior, and forwards UTF-16 code units to the Wasm text box. Input under composition is forwarded after composition ends. The managed TextChanged handler formats the preview, which WebGPU renders on the canvas.

Run the native/browser parity check with:

    node scripts/winforms-textbox.mjs --verify

Following the owner direction on #329, it opens no desktop UI by default. [windows-native.json](windows-native.json) holds only what `Desktop/Program.cs` asserts on Windows: Clear returns focus to the text box. The browser is compared with that. No Windows output was ever recorded, so the text states and control bounds are a browser-only check: no Windows reference recorded; owner direction 2026-12-02. The evidence lists them under `notComparedWithWindows`. `--capture-windows` runs the real `Desktop` program and rewrites the recording, which carries a hash of the native program's sources so that a changed program fails as stale. The check covers the text control and preview through Unicode entry, selection replacement, Backspace and Clear. It also checks input focus and compares pixels inside the WebGPU preview. npm test checks default and explicit null string fields, replacement and independent objects, combining characters, and copying UTF-16 input before it is mutated. The self-recompiled compiler reruns those cases.

[Stage 34](../stage-34-shared-winforms-source/README.md) adds shared source for control initialization and the event handler bodies used by this demo.

import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { serveIntake } from "../stage-73-executable-intake/server.mjs";
import { gdiAssets } from "./gdi-assets.mjs";

export function launchAssets(compiler, route) {
    const stage = join(root, "demos/stage-74-executable-entry");
    // Both launcher workers load the same runtime with relative static imports.
    return [
        ["/StandardWasm.Compiler.wasm", ["application/wasm", compiler]],
        ["/scripts/native-imports.mjs", ["text/javascript", join(root, "scripts/native-imports.mjs")]],
        // Decisions 0162/0163: resource-host imports the runtime hash host.
        ["/scripts/runtime-hash-host.mjs", ["text/javascript", join(root, "scripts/runtime-hash-host.mjs")]],
        ["/stage-73-executable-intake/loader/pe.mjs", ["text/javascript",
            join(root, "demos/stage-73-executable-intake/loader/pe.mjs")]],
        ...["launch", "launch-worker", "companions", "resource-host", "fatal-host", "com-host",
            "dynamic-library-host", "callback-host", "native-call-host", "guest-callbacks", "stream-helpers", "icu-sidecar", "mono-locale-host", "temp-path-host", "desktop-kernel32", "desktop-system-modules", "full-path-host", "long-path-host", "win32-path-input", "win32-upcase",
            "frameworks", "win32-host", "activation-context", "dpi-awareness", "display-context", "windows-version",
            "window-state", "window-adapter", "window-rect", "window-messages", "window-events", "window-send", "window-paint",
            "thread-handle-host", "window-station-host", "user32-host", "window-geometry", "keyboard-layout", "keyboard-input",
            "mouse-input", "message-waits", "window-caret", "dpi-metrics", "system-metrics-dpi", "window-text", "window-relations", "system-menu", "window-cursor", "icon-host", "system-metrics", "window-activation", "window-show", "window-frame",
            "window-surfaces", "window-clipping", "platform-services", "kernel32-host", "ole-host", "advapi-host", "file-host", "comctl-host", "imm-host", "system-messages", "nls-locale-data", "wtsapi-host", "globalization-host", "eventpipe-host", "shell-host", "accessibility-host", "time-zone-host", "system-classes", "edit-class", "control-colors", "ui-state", "window-class-queries", "code-page-host"].map(name => [
            route + "/" + name + ".mjs", ["text/javascript", join(stage, name + ".mjs")]
        ]),
        ...gdiAssets(route, stage),
        [route + "/time-zones.json", ["application/json", join(stage, "time-zones.json")]],
        [route + "/edit-font-margins.json", ["application/json", join(stage, "edit-font-margins.json")]]
    ];
}

// extra: more [path, [content type, file]] assets, such as winforms:traps' /prebuilt/ module and trap list.
// Served by this HTTP server, a 140 MB module reaches the page as an ordinary response; a Playwright
// route.fulfill sends its body through the DevTools protocol, which killed the page (#232).
export function serveLaunch(port, compiler, extra = []) {
    return serveIntake(port, new Map([...launchAssets(compiler, "/launch"), ...extra]));
}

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
        ["/stage-73-executable-intake/loader/pe.mjs", ["text/javascript",
            join(root, "demos/stage-73-executable-intake/loader/pe.mjs")]],
        ...["launch", "launch-worker", "companions", "resource-host", "fatal-host", "com-host",
            "dynamic-library-host", "callback-host", "native-call-host", "guest-callbacks", "stream-helpers", "icu-sidecar", "mono-locale-host", "temp-path-host", "full-path-host", "long-path-host", "win32-path-input", "win32-upcase",
            "frameworks", "win32-host", "activation-context", "dpi-awareness", "display-context", "windows-version",
            "window-state", "window-adapter", "window-rect", "window-messages", "window-events", "window-send", "window-paint",
            "thread-handle-host", "window-station-host", "user32-host", "window-geometry", "keyboard-layout", "keyboard-input",
            "mouse-input", "message-waits", "window-caret", "dpi-metrics", "system-metrics-dpi", "window-text", "window-relations", "system-menu", "window-cursor", "icon-host", "system-metrics", "window-activation", "window-show", "window-frame",
            "window-surfaces", "window-clipping", "platform-services", "kernel32-host", "ole-host", "advapi-host", "file-host", "comctl-host", "imm-host", "system-messages", "wtsapi-host", "globalization-host", "eventpipe-host", "shell-host", "accessibility-host", "hresult-exceptions", "time-zone-host", "system-classes", "control-colors", "ui-state", "window-class-queries", "code-page-host"].map(name => [
            route + "/" + name + ".mjs", ["text/javascript", join(stage, name + ".mjs")]
        ]),
        ...gdiAssets(route, stage),
        [route + "/time-zones.json", ["application/json", join(stage, "time-zones.json")]],
        [route + "/hresult-exceptions.json", ["application/json", join(stage, "hresult-exceptions.json")]]
    ];
}

export function serveLaunch(port, compiler) {
    return serveIntake(port, new Map(launchAssets(compiler, "/launch")));
}

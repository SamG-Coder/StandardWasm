import { join } from "node:path";

// The lane D drawing modules a launch serves beside resource-host.mjs (decision 0116).
export function gdiAssets(route, stage) {
    return [
        ...["gdi-host", "gdi-region", "gdi-backend-canvas", "text-host"].map(name =>
            [route + "/" + name + ".mjs", ["text/javascript", join(stage, name + ".mjs")]]),
        [route + "/gdi-font-metrics.json", ["application/json", join(stage, "gdi-font-metrics.json")]]
    ];
}

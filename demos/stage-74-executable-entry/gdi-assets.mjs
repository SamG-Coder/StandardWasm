import { join } from "node:path";

// The lane D drawing modules a launch serves beside resource-host.mjs (decision 0116).
export function gdiAssets(route, stage) {
    return [
        ...["gdi-host", "gdi-region", "gdi-backend-canvas", "text-host", "gdi-glyphs", "gdi-drawtext", "uxtheme-host", "presenter", "presenter-page"].map(name =>
            [route + "/" + name + ".mjs", ["text/javascript", join(stage, name + ".mjs")]]),
        ...["gdi-font-metrics", "gdi-glyphs", "uxtheme-aero"].map(name =>
            [route + "/" + name + ".json", ["application/json", join(stage, name + ".json")]])
    ];
}

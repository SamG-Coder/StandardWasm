import { join } from "node:path";

// The lane D drawing modules a launch serves beside resource-host.mjs (decisions 0116 and 0135).
export function gdiAssets(route, stage) {
    return [
        ...["gdi-host", "gdi-region", "gdi-backend-canvas", "text-host", "gdi-glyphs", "gdi-drawtext", "uxtheme-host",
            "gdiplus-host", "gdiplus-raster", "gdiplus-images", "gdiplus-halftone", "gdi-palettes", "presenter", "presenter-page",
            "gdiplus-codecs", "image-codecs", "memory-streams", "gdiplus-fonts", "gdiplus-text", "gdiplus-glyphs"].map(name =>
            [route + "/" + name + ".mjs", ["text/javascript", join(stage, name + ".mjs")]]),
        ...["gdi-font-metrics", "gdi-glyphs", "uxtheme-aero", "system-icons", "gdiplus-font-families", "gdiplus-advances", "gdiplus-glyphs"].map(name =>
            [route + "/" + name + ".json", ["application/json", join(stage, name + ".json")]])
    ];
}

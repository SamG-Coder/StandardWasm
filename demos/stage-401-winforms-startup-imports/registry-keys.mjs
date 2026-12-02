// Stage 401 (#329, lane F). The native entries a browser launch can answer, as registry keys
// ("user32!GetMessageW"). This builds the registry the same way
// stage-74-executable-entry/resource-host.mjs does for a launch that wants native imports (the
// `wantsNative` branch), from the same exported factories, and returns its keys. It runs in Node and
// creates no window, page or worker. Keep it in step with that branch when hosts are added there.
import { nativeKey, windowsClock, windowsScalars } from "../../scripts/native-imports.mjs";
import { createGdiHost } from "../stage-74-executable-entry/gdi-host.mjs";
import { createGdiPalettes } from "../stage-74-executable-entry/gdi-palettes.mjs";
import { createGdiplusHost } from "../stage-74-executable-entry/gdiplus-host.mjs";
import { createIconHost } from "../stage-74-executable-entry/icon-host.mjs";
import { monoLocaleEntry, monoLocaleModule } from "../stage-74-executable-entry/mono-locale-host.mjs";
import { createPlatformServices } from "../stage-74-executable-entry/platform-services.mjs";
import { createUser32Registry } from "../stage-74-executable-entry/user32-host.mjs";
import { createUxThemeHost } from "../stage-74-executable-entry/uxtheme-host.mjs";
import { createWindowState } from "../stage-74-executable-entry/window-state.mjs";

export function registryKeys() {
    const windows = createWindowState();
    const registry = { ...windowsScalars, ...windowsClock, ...createPlatformServices({ windows }),
        "qcall!NativeLibrary_GetSymbol": null };
    Object.assign(registry, createUser32Registry(windows));
    const gdi = createGdiHost({ extensions: [createGdiPalettes] });
    Object.assign(registry, gdi.registry);
    const icons = createIconHost({ gdi });
    Object.assign(registry, icons.registry);
    Object.assign(registry, createGdiplusHost({ gdi, iconImage: icons.iconImage }).registry);
    Object.assign(registry, createUxThemeHost({ gdi, appThemed: true, dpi: 96 }).registry);
    registry[nativeKey(monoLocaleModule, monoLocaleEntry)] = null;
    return new Set(Object.keys(registry));
}

import assert from "node:assert/strict";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { createKernel32Registry } from "../stage-74-executable-entry/kernel32-host.mjs";
import { createWindowState } from "../stage-74-executable-entry/window-state.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";

// Stage 412 (issues #274 and #329, lane E, decision 0124): the launch culture's NLS names
// (GetLocaleInfoEx user default LOCALE_SNAME, GetUserPreferredUILanguages MUI_LANGUAGE_NAME) with
// CoreLib's declarations. The x86 CLR calls the real kernel32; the oracle also records the machine's
// names, and the Edge launch is given the same names as its culture, so the cases compare the buffer
// protocol and errors exactly.
{
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, pinvoke: 0, memory };
    const kernel = createKernel32Registry({ windows: createWindowState(), culture: { locale: "en-US", uiLanguages: ["en-US"] } });
    // Another named locale is answered only from Stage 831's NLS recording, and a locale it lacks is diagnosed.
    assert.throws(() => kernel["kernel32!GetLocaleInfoEx"](state, 64, 0x5c, 0, 0), /no recorded Windows NLS data/);
    assert.throws(() => kernel["kernel32!GetLocaleInfoEx"](state, 0, 0x2, 0, 0), /only for LOCALE_NAME_USER_DEFAULT/);
    assert.throws(() => kernel["kernel32!GetUserPreferredUILanguages"](state, 0x4, 0, 0, 128), /only for MUI_LANGUAGE_NAME/);
    // The default launch culture follows the page.
    assert.equal(createKernel32Registry({ windows: createWindowState() })["kernel32!GetLocaleInfoEx"](state, 0, 0x5c, 0, 0),
        (globalThis.navigator?.language || "en-US").length + 1);
}

const stage = join(root, "demos", "stage-412-launch-culture-names");
const prepared = prepareOracle(stage, "Fixture", "CultureNamesFixture", "launch-culture-names");
console.log("Windows launch culture: " + JSON.stringify(prepared.oracle.culture) + ".");
await verifyInEdge(prepared, ["kernel32", "internalcall"], "launch culture name results", { culture: prepared.oracle.culture });

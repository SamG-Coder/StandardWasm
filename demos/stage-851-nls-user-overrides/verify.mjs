import assert from "node:assert/strict";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { createKernel32Registry } from "../stage-74-executable-entry/kernel32-host.mjs";
import { nlsLocaleData } from "../stage-74-executable-entry/nls-locale-data.mjs";
import { createWindowState } from "../stage-74-executable-entry/window-state.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";
import { writeNlsLocaleData } from "./record-nls.mjs";

// Stage 851 (#232, lane C3b): the Windows NLS locale data CoreLib reads with user overrides in ICU mode, answered in
// the browser from this machine's recording (nls-locale-data.mjs). STANDARDWASM_RECORD_NLS=1 re-records it.
{
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, pinvoke: 0, memory };
    const kernel = createKernel32Registry({ windows: createWindowState(), culture: { locale: "en-US", uiLanguages: ["en-US"] } });
    const name = (address, text) => {
        const view = new DataView(memory.buffer);
        [...text, "\0"].forEach((unit, i) => view.setUint16(address + 2 * i, unit.charCodeAt(0), true));
        return address;
    };
    const lookup = (locale, type) => kernel["kernel32!GetLocaleInfoEx"](state, name(64, locale), type, 256, 64);
    // A recorded answer, matched without case as Windows matches locale names.
    assert.equal(lookup("EN-us", 0x14), 2);
    assert.equal(new DataView(memory.buffer).getUint16(256, true), "$".charCodeAt(0));
    // A locale that was not recorded is diagnosed, never answered from another locale's data.
    assert.throws(() => lookup("en-GB", 0x14), /no recorded Windows NLS data for locale "en-GB"/);
    // So is an LCType or flag that was not recorded: LOCALE_NOUSEROVERRIDE, LOCALE_SDURATION (0x5d).
    assert.throws(() => lookup("en-US", 0x80000014), /no recorded en-US answer for LCType 0x80000014/);
    assert.throws(() => lookup("en-US", 0x5d), /no recorded en-US answer for LCType 0x5d/);
    // The user default answers only LOCALE_SNAME.
    assert.throws(() => kernel["kernel32!GetLocaleInfoEx"](state, 0, 0x14, 256, 64), /only for LOCALE_NAME_USER_DEFAULT/);
}

const stage = join(root, "demos", "stage-851-nls-user-overrides");
const prepared = prepareOracle(stage, "Fixture", "NlsUserOverridesFixture", "nls-user-overrides");
const table = join(root, "demos", "stage-74-executable-entry", "nls-locale-data.mjs");
if (process.env.STANDARDWASM_RECORD_NLS === "1") {
    writeNlsLocaleData(prepared.oracle, table);
    console.log("Recorded the NLS data of " + Object.keys(prepared.oracle.nls).join(", ") + " into " + table + "; rerun to compare.");
    process.exit(0);
}
// The checked-in table must still be this Windows' data.
assert.deepEqual(JSON.parse(JSON.stringify(nlsLocaleData)), prepared.oracle.nls, "nls-locale-data.mjs differs from this Windows; re-record it");
await verifyInEdge(prepared, ["kernel32", "internalcall"], "NLS user-override results");

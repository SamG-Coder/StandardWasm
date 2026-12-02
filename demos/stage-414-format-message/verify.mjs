import assert from "node:assert/strict";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { createKernel32Registry } from "../stage-74-executable-entry/kernel32-host.mjs";
import { systemMessages } from "../stage-74-executable-entry/system-messages.mjs";
import { createWindowState } from "../stage-74-executable-entry/window-state.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";
import { writeSystemMessages } from "./record-messages.mjs";

// Stage 414 (issues #274 and #329, lane E, decision 0127): FormatMessageW as CoreLib's GetMessage calls
// it, compared with the real kernel32 through the x86 CLR in Edge. The browser answers from
// system-messages.mjs, recorded from this Windows; STANDARDWASM_RECORD_MESSAGES=1 re-records it.
{
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, pinvoke: 0, memory };
    const kernel = createKernel32Registry({ windows: createWindowState() });
    // Module and string sources, allocated buffers and other languages are diagnosed.
    assert.throws(() => kernel["kernel32!FormatMessageW"](state, 0x1000 | 0x800, 0, 2, 0, 64, 256, 0), /modelled only/);
    assert.throws(() => kernel["kernel32!FormatMessageW"](state, 0x1000 | 0x100, 0, 2, 0, 64, 256, 0), /modelled only/);
    assert.throws(() => kernel["kernel32!FormatMessageW"](state, 0x1200, 0, 2, 1033, 64, 256, 0), /modelled only/);
    // An id Windows has a message for that was not recorded is diagnosed, never reported as missing.
    assert.throws(() => kernel["kernel32!FormatMessageW"](state, 0x1200, 0, 7, 0, 64, 256, 0), /no recorded system message/);
}

const stage = join(root, "demos", "stage-414-format-message");
const prepared = prepareOracle(stage, "Fixture", "FormatMessageFixture", "format-message");
const table = join(root, "demos", "stage-74-executable-entry", "system-messages.mjs");
if (process.env.STANDARDWASM_RECORD_MESSAGES === "1") {
    writeSystemMessages(prepared.oracle, table);
    console.log("Recorded " + Object.keys(prepared.oracle.messages).length + " system messages into " + table + "; rerun to compare.");
    process.exit(0);
}
// The checked-in table must still be this Windows' text.
assert.deepEqual({ ...systemMessages }, prepared.oracle.messages, "system-messages.mjs differs from this Windows; re-record it");
await verifyInEdge(prepared, ["kernel32", "internalcall"], "FormatMessageW system message results");

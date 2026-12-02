import assert from "node:assert/strict";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { createCommonControlsRegistry } from "../stage-74-executable-entry/comctl-host.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";

// Stage 410 (issues #274 and #329, lane E, decision 0121): COMCTL32 InitCommonControlsEx inside the
// Common Controls 6 activation context, compared with the real comctl32 through the x86 CLR in Edge.
// Edge runs the fixture through the Stage 74 launch host, so the activation context comes from the
// dedicated bindings and the manifest file from the launch mount (Stages 393 and 394).
const directory = String.raw`C:\Users\Guest\AppData\Local\Temp\stage410`;
const filesystem = { currentDirectory: directory, longPathMount: { root: directory, entries: [] } };

// Host-only contract, without compiling: a null request is the decision 0083 access violation, and
// the last error is never touched.
{
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 1234, pinvoke: 0, memory };
    const comctl = createCommonControlsRegistry();
    assert.throws(() => comctl["comctl32!InitCommonControlsEx"](state, 0), /access violation/);
    new DataView(memory.buffer).setUint32(64, 8, true);
    assert.equal(comctl["comctl32!InitCommonControlsEx"](state, 64), 1);
    assert.equal(state.system, 1234);
}

const stage = join(root, "demos", "stage-410-common-controls-init");
await verifyInEdge(prepareOracle(stage, "Fixture", "CommonControlsFixture", "common-controls-init"),
    ["kernel32", "comctl32"], "COMCTL32 InitCommonControlsEx results", { filesystem, production: true });

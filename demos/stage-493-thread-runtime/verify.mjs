import assert from "node:assert/strict";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";
import { createKernel32Registry } from "../stage-74-executable-entry/kernel32-host.mjs";
import { createWindowState } from "../stage-74-executable-entry/window-state.mjs";

// Stage 493 (lane E of #329, decision 0172): single-thread runtime QCalls through Thread.SpinWait, Thread.Yield, Thread.Name
// and Debugger.Log. The same Cases.cs runs on the Windows x86 CLR main thread and in Edge; every case must match.

// Host-only contract, without compiling: a second managed thread and a foreign thread handle are located errors.
{
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, pinvoke: 0, memory };
    const kernel32 = createKernel32Registry({ windows: createWindowState() });
    assert.throws(() => kernel32["qcall!ThreadNative_Start"](state, -0x80000000, 0, 2, 0, 0), /one thread/);
    assert.throws(() => kernel32["qcall!ThreadNative_InformThreadNameChange"](state, 5, 64, 1), /only its main thread/);
    assert.equal(kernel32["qcall!ThreadNative_YieldThread"](state), 0);
}

const stage = join(root, "demos", "stage-493-thread-runtime");
const prepared = prepareOracle(stage, "Fixture", "ThreadRuntimeFixture", "thread-runtime");
// Through the Stage 74 launch host, which provides the runtime imports (standardwasm:runtime) the CoreLib callers need.
await verifyInEdge(prepared, ["qcall"], "thread runtime results", { production: true });

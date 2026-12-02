import assert from "node:assert/strict";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { createAdvapiRegistry } from "../stage-74-executable-entry/advapi-host.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";

// Stage 392 (issues #274 and #329, lane E, decision 0115): the ADVAPI32 event tracing provider API
// that CoreLib's EventSource reaches, as on a machine where no trace session enables the provider,
// compared with the real advapi32 through the x86 CLR in Edge. Information classes Windows defines
// but the host does not model are diagnosed, which is checked first without compiling.
{
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, pinvoke: 0, memory };
    const etw = createAdvapiRegistry();
    assert.equal(etw["advapi32!EventRegister"](state, 64, 0, 0, 128), 0);
    const handle = new DataView(memory.buffer).getBigInt64(128, true);
    assert.notEqual(handle, 0n);
    assert.throws(() => etw["advapi32!EventSetInformation"](state, handle, 0, 0, 0), /is not modelled/);
    assert.equal(etw["advapi32!EventSetInformation"](state, handle, 4, 0, 0), 50);
    // Registrations and the activity ID belong to one launch.
    assert.equal(createAdvapiRegistry()["advapi32!EventUnregister"](state, handle), 6);
}

const stage = join(root, "demos", "stage-392-advapi32-event-tracing");
await verifyInEdge(prepareOracle(stage, "Fixture", "EventTracingFixture", "advapi32-event-tracing"),
    ["advapi32"], "ADVAPI32 event tracing results");

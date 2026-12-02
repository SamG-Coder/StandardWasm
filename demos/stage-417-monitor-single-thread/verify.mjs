import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import assert from "node:assert/strict";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";
import { createMonitorHost } from "../stage-74-executable-entry/resource-host.mjs";

// Stage 417 (lane E of #329, decision 0144): System.Threading.Monitor on one thread. The same Cases.cs runs
// on the Windows x86 CLR main thread and in Edge, where the compiler lowers Monitor members to its
// changeMonitorDepth import (standardwasm:threading) rather than to native entries.
// Host contract, without compiling: delta 0 reports ownership; a wait only another thread could end
// (delta 2: Wait(object), Wait(object, -1) or a positive timeout) is a located diagnostic.
{
    const host = createMonitorHost(), gate = {};
    assert.equal(host.changeMonitorDepth(gate, 0), 0);
    assert.equal(host.changeMonitorDepth(gate, 1), 1);
    assert.equal(host.changeMonitorDepth(gate, 0), 1);
    assert.throws(() => host.changeMonitorDepth(gate, 2), /another thread.s Pulse/);
    assert.equal(host.changeMonitorDepth(gate, -1), 1);
    assert.equal(host.changeMonitorDepth(gate, 0), 0);
}

const stage = join(root, "demos", "stage-417-monitor-single-thread");
const prepared = prepareOracle(stage, "Fixture", "MonitorFixture", "monitor-single-thread");
console.log("Oracle cases: " + prepared.oracle.cases.map(c => c.name + "=" + c.expected).join(", "));
await verifyInEdge(prepared, [], "Monitor results", { production: true });

import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 542 (#329 lane A): calls through `internal` and `private protected` virtual slots, and through virtual slots
// whose `in` parameters carry `modreq(InAttribute)` (EventProvider.WriteEvent's EventWriteTransfer call). The x86 CLR runs
// the same DLL as the oracle; Node and Edge must return its values, and Reject* kernels stay -2.
const { evidence, oracle, files } = prepareOracleStage("stage-542-internal-virtual-slots", "internal-virtual-slots",
    "bin/Release/net10.0/InternalVirtualSlots.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " internal virtual slot results from the x86 CLR " + oracle.runtime +
    " (internal and private protected overrides, in parameters with modreq(InAttribute), EventWriteTransfer's shape).");

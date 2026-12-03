import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 438 (#329 lane A, decision 0158): a struct local whose address escapes as a pointer lives in a native frame
// slot; passing `ref` to it to a managed method lends a managed copy that is written back right after the call
// (EventSource.WriteEventWithRelatedActivityIdCore's ActivityTracker.OnStart(ref Guid, ref Guid)). Also an
// explicit-layout field reached by ldflda as a method receiver. The x86 CLR runs the same DLL as the oracle; Node and
// Edge must return its values and must diagnose (status -2) the Reject* kernels.
const { evidence, oracle, files } = prepareOracleStage("stage-438-native-value-borrows", "native-value-borrows",
    "bin/Release/net10.0/NativeValueBorrows.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " native value borrow results from the x86 CLR " + oracle.runtime +
    " (ref arguments to native-frame structs written back after the call; explicit receivers through ldflda).");

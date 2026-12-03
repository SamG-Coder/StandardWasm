import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 379 (issue #343, #329 lane A): a field store into a struct local before (and after) its address escapes
// as a pointer. `ldloca s; <value>; stfld F` writes the local's native frame slot through decision 0071's p->F
// path. Before the fix the method was rejected at the ldloca with -2. The x86 CLR runs the same DLL as the
// oracle; Node and Edge must return its values and must diagnose (status -2) the Reject* kernels.
const { evidence, oracle, files } = prepareOracleStage("stage-379-frame-struct-field-stores", "frame-struct-field-stores",
    "bin/Release/netstandard2.0/FrameStructFieldStores.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " frame struct field-store results from the x86 CLR " + oracle.runtime +
    " (the #343 critical-section shape, field stores before and after &s escapes; a conditional store diagnosed).");

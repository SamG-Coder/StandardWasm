import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 439 (#329 lane A): CoreLib's own MemoryMarshal.GetArrayDataReference<T>(T[]) calls, whose IL calls itself (a
// JIT intrinsic), lowered like the MemberRef form with T resolved in the caller's generic context. The x86 CLR runs the
// same DLL as the oracle; Node and Edge must return its values.
const { evidence, oracle, files } = prepareOracleStage("stage-439-core-array-data-references", "core-array-data-references",
    "bin/Release/net10.0/CoreArrayDataReferences.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " CoreLib array data reference results from the x86 CLR " + oracle.runtime +
    " (Array.Copy, Fill, Clear and List<T>.ToArray over int, long, uint and char arrays).");

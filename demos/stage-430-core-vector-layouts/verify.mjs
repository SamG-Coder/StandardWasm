import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 430 (decision 0109, #329 lane A): CoreLib Vector64/128/256<T> admitted as sized layouts, not SIMD.
// Their [StructLayout(Size)] equals the proven natural size of their fields, so they are ordinary nested value
// structs, as in IndexOfAnyAsciiSearcher.AsciiState (SearchValues). Also a `private protected` constructor of a
// generic base class. The x86 CLR runs the same DLL as the oracle; Node and Edge must return its values and must
// diagnose (status -2) the Reject* kernels: SIMD operations keep their existing support or diagnostic.
const { evidence, oracle, files } = prepareOracleStage("stage-430-core-vector-layouts", "core-vector-layouts",
    "bin/Release/net10.0/CoreVectorFields.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " core vector layout results from the x86 CLR " + oracle.runtime +
    " (Vector64/128/256 fields in structs and classes, a private protected generic base constructor; byte-lane SIMD diagnosed).");

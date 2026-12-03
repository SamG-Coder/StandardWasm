import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 378 (issue #342, #329 lane A): the address of an int64/uint64 local (`ldloca; conv.u`) passed as a
// pointer. The local gets an eight-byte native frame word, as int32 and native-int locals already do. Before
// the fix the compiler returned -1 (malformed) on this valid IL. The x86 CLR runs the same DLL as the oracle;
// Node and Edge must return its values.
const { evidence, oracle, files } = prepareOracleStage("stage-378-wide-frame-addresses", "wide-frame-addresses",
    "bin/Release/netstandard2.0/WideFrameAddresses.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " int64 frame-address results from the x86 CLR " + oracle.runtime +
    " (ulong/long locals written and read through pointers, the fourth of four locals, in a loop).");

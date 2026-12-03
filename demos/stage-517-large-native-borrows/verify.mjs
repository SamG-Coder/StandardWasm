import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 517 (#329 lane C2, fix forward for decision 0158): a decision 0158 borrow of a large nested native-frame
// struct. SystemInformation.GetMenuFontForDpi lends NONCLIENTMETRICSW (504 bytes: five LOGFONTWs, each with a
// fixed char buffer) by `ref`. Loading it into the managed cell and storing it back overran the function's code
// buffer, so the Stage 117 census threw IndexOutOfRangeException. The x86 CLR runs the same DLL as the oracle;
// Node and Edge must return its values.
const { evidence, oracle, files } = prepareOracleStage("stage-517-large-native-borrows", "large-native-borrows",
    "bin/Release/net10.0/LargeNativeBorrows.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " large native borrow results from the x86 CLR " + oracle.runtime +
    " (NONCLIENTMETRICSW-shaped slots lent by ref and written back).");

import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 541 (#329 lane A, decision 0159): castclass and isinst to a closed generic interface whose variant slot holds a
// reference type, tested at run time with variance (ConcurrentDictionary.GrowTable's IEqualityComparer<TKey> cast). The
// x86 CLR runs the same DLL as the oracle; Node and Edge must return its values, and Reject* kernels stay -2.
const { evidence, oracle, files } = prepareOracleStage("stage-541-variant-interface-casts", "variant-interface-casts",
    "bin/Release/net10.0/VariantInterfaceCasts.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " variant interface cast results from the x86 CLR " + oracle.runtime +
    " (in and out slots over classes, interfaces and String; failing isinst and castclass; array arguments diagnosed).");

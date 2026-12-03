import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 221 (issue #256, decision 0092): multicast general delegates. Func/Action instantiations
// and delegate TypeDefs share EventHandler's invocation list with a nominal delegate type, so
// Delegate.Combine/Remove, field-like events, CompareExchange and checked casts from Delegate or
// object work. The x86 CLR runs the same DLL as the oracle; Node and Edge must return its values
// and must diagnose (status -2) the Reject* kernels.
const { evidence, oracle, files } = prepareOracleStage("stage-221-multicast-delegates", "multicast-delegates",
    "bin/Release/netstandard2.0/MulticastDelegateFixture.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " multicast delegate results from the x86 CLR " + oracle.runtime +
    " (order, removal, events, Delegate slots, nominal casts and equality; Func<int> diagnosed).");

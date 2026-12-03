import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 164 (issue #256, decision 0088): one delegate representation wherever a delegate type is
// declared (so C#'s cached-lambda fields work), and delegates over open static methods. The x86
// CLR runs the same DLL as the oracle; Node and Edge must return its values.
const { evidence, oracle, files } = prepareOracleStage("stage-164-delegate-representation", "delegate-representation",
    "bin/Release/netstandard2.0/DelegateFixture.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " delegate results from the x86 CLR " + oracle.runtime + " (cached lambdas, static targets, events and null rules).");

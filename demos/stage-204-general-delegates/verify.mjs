import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 204 (issue #256, decision 0091): System.Func`1..`5, System.Action`1..`4 and non-generic
// delegate TypeDefs with any Wasm-storable signature. The x86 CLR runs the same DLL as the oracle;
// Node and Edge must return its values, and must diagnose (status -2) the Reject* kernels whose
// delegate casts, type tests, multicast or self-referential signatures stay unsupported.
const { evidence, oracle, files } = prepareOracleStage("stage-204-general-delegates", "general-delegates",
    "bin/Release/netstandard2.0/GeneralDelegateFixture.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " general delegate results from the x86 CLR " + oracle.runtime +
    " (Func, Action and delegate TypeDefs, casts and multicast; self-reference diagnosed).");

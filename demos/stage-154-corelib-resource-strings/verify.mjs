import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 154 (issue #304, decision 0081): CoreLib's parameterless exception constructors read
// their default messages through SR properties. The compiler folds SR.GetResourceString("key")
// from CoreLib's embedded neutral resources, so they compile without ResourceManager. The x86
// CLR runs the same DLL as the oracle; Node and Edge must return its values.
const { evidence, oracle, files } = prepareOracleStage("stage-154-corelib-resource-strings", "corelib-resource-strings",
    "bin/Release/net10.0/ResourceStringFixture.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " default-message exception results from the x86 CLR " + oracle.runtime + " with CoreLib SR strings folded.");

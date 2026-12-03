import assert from "node:assert/strict";
import { runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 576 (#329 swarm G4): Object.ToString dispatched on a widened System.Type value (decision 0110),
// the WinForms trapping build's stop at Exception.GetClassName. The x86 CLR runs the same DLL as the
// oracle; Edge must return its values.
const { evidence, oracle, files } = prepareOracleStage("stage-576-descriptor-tostring", "descriptor-tostring",
    "bin/Release/net10.0/DescriptorToString.dll");

const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.equal(edge.length, oracle.cases.length);
writeOracleResults(evidence, oracle, version, edge);
console.log("Edge " + version + " matched " + edge.length + " Type.ToString results from the x86 CLR " +
    oracle.runtime + " (widened Type receivers: static fields, nested, array and core types, Exception.GetType, null, object views).");

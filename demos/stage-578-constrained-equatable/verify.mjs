import assert from "node:assert/strict";
import { runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 578 (#329 swarm G4): constrained IEquatable<T>.Equals through an argument address, CoreLib's
// GenericEqualityComparer<T>.Equals on the Exception.Message path. The x86 CLR runs the same DLL as the
// oracle; Edge must return its values.
const { evidence, oracle, files } = prepareOracleStage("stage-578-constrained-equatable", "constrained-equatable",
    "bin/Release/net10.0/ConstrainedEquatable.dll");

const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.equal(edge.length, oracle.cases.length);
writeOracleResults(evidence, oracle, version, edge);
console.log("Edge " + version + " matched " + edge.length + " constrained IEquatable<T>.Equals results from the x86 CLR " +
    oracle.runtime + " (int and uint, struct, class and virtual Equals arguments; string and char diagnosed).");

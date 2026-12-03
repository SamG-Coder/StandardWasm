import assert from "node:assert/strict";
import { runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 577 (#329 swarm G4, decision 0188): Type.GetEnumUnderlyingType() on runtime Type descriptors, the
// WinForms census's largest dispatch blocker (Enum.TryFormatUnconstrained). The x86 CLR runs the same DLL as
// the oracle; Edge must return its values.
const { evidence, oracle, files } = prepareOracleStage("stage-577-enum-underlying-type", "enum-underlying-type",
    "bin/Release/net10.0/EnumUnderlyingType.dll");

const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.equal(edge.length, oracle.cases.length);
writeOracleResults(evidence, oracle, version, edge);
console.log("Edge " + version + " matched " + edge.length + " GetEnumUnderlyingType results from the x86 CLR " +
    oracle.runtime + " (enums of every width, typeof identity, non-enum ArgumentException, null receiver).");

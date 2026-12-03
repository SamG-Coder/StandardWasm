import assert from "node:assert/strict";
import { runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 425 (#448 phase 1, #329 lane C2): a compiler prerequisite of CoreLib's ComWrappers. A blittable
// struct with a volatile field (ComWrappers.ManagedObjectWrapper) reached through a pointer field, and an
// explicit-layout struct with a volatile field. The x86 CLR runs the same DLL as the oracle;
// Edge must return its values.
const { evidence, oracle, files } = prepareOracleStage("stage-425-comwrappers-prerequisites", "comwrappers-prerequisites",
    "bin/Release/net10.0/ComWrappersPrerequisites.dll");

const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.equal(edge.length, oracle.cases.length);
writeOracleResults(evidence, oracle, version, edge);
console.log("Edge " + version + " matched " + edge.length + " ComWrappers prerequisite results from the x86 CLR " +
    oracle.runtime + " (volatile fields in sequential and explicit structs through pointers).");

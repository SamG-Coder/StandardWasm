import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 431 (#329 lane A): `constrained. !!T callvirt` IComparable<T>.CompareTo and Object.Equals with T = UInt32,
// as CoreLib's ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)index, (uint)length) does in String.Insert. UInt32
// shares Int32's four-byte receiver cell, and the original UInt32 bodies run. The x86 CLR runs the same DLL as the
// oracle; Node and Edge must return its values and must diagnose (status -2) the Reject* kernels.
const { evidence, oracle, files } = prepareOracleStage("stage-431-unsigned-constrained-calls", "unsigned-constrained-calls",
    "bin/Release/netstandard2.0/ConstrainedScalars.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " constrained scalar results from the x86 CLR " + oracle.runtime +
    " (UInt32 and Int32 CompareTo/Equals through constrained calls; Int64 diagnosed).");

import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 433 (#329 lane A, decision 0137): the layouts behind the WinForms `NativeRuntimeEventSource.Log` stop.
// An explicit Size that restates the fields' extent (EventDescriptor), a union whose bool, native integer and nested
// struct members have no slot lowering (PropertyValue.Scalar: those members are diagnosed where accessed, the rest
// keep their shared slot), and a class that names itself in its generic base (NameInfo : ConcurrentSetItem<K,
// NameInfo>) with its class-type constraint. The x86 CLR runs the same DLL as the oracle; Node and Edge must return
// its values and must diagnose (status -2) the Reject* kernels.
const { evidence, oracle, files } = prepareOracleStage("stage-433-tracing-type-layouts", "tracing-type-layouts",
    "bin/Release/netstandard2.0/TracingTypeLayouts.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " tracing type layout results from the x86 CLR " + oracle.runtime +
    " (EventDescriptor sizes, Scalar unions, CRTP bases; unrepresented members diagnosed).");

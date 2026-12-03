import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 181 (issue #256): CoreLib's own field-like event accessors, AppDomain.ProcessExit's
// add/remove, compile as written: Delegate.Combine/Remove by MethodDef, castclass EventHandler and
// Interlocked.CompareExchange<EventHandler>. The x86 CLR runs the same DLL as the oracle; Node
// and Edge must return its values.
const { evidence, oracle, files } = prepareOracleStage("stage-181-corelib-event-accessors", "corelib-event-accessors",
    "bin/Release/netstandard2.0/EventAccessorFixture.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " ProcessExit accessor results from the x86 CLR " + oracle.runtime + " through CoreLib's original add/remove loops.");

import assert from "node:assert/strict";
import { runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 575 (#329 swarm G4): platform generic delegates the WinForms census stopped at with "delegate
// target (ldftn)" and at their Invoke: Predicate<T>, Comparison<T>, EventHandler<T> and
// Action<object, EventArgs>. The x86 CLR runs the same DLL as the oracle; Edge must return its values.
const { evidence, oracle, files } = prepareOracleStage("stage-575-platform-generic-delegates", "platform-generic-delegates",
    "bin/Release/net10.0/PlatformGenericDelegates.dll");

const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.equal(edge.length, oracle.cases.length);
writeOracleResults(evidence, oracle, version, edge);
console.log("Edge " + version + " matched " + edge.length + " platform generic delegate results from the x86 CLR " +
    oracle.runtime + " (Predicate<T>, Comparison<T>, EventHandler<T>, Action<object, EventArgs>).");

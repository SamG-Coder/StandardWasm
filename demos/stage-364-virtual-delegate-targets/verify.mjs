import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 364 (issue #256, decision 0093): ldvirtftn delegate targets. `dup; ldvirtftn M` binds the
// delegate thunk to M's virtual dispatcher, so invocation selects the target's override. The x86
// CLR runs the same DLL as the oracle; Node and Edge must return its values and must diagnose
// (status -2) the Reject* kernels.
const { evidence, oracle, files } = prepareOracleStage("stage-364-virtual-delegate-targets", "virtual-delegate-targets",
    "bin/Release/netstandard2.0/VirtualTargetFixture.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " virtual delegate-target results from the x86 CLR " + oracle.runtime +
    " (overrides, sealed, abstract, interface, shared dispatcher arms, EventHandler, null receiver; generic virtuals diagnosed).");

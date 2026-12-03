import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 434 (#329 lane A): static long fields whose address is taken, as in Lock.TryEnterSlow's
// Interlocked.Increment(ref s_contentionCount). Such a field lives in a one-element Int64 cell, so every access
// and every `ref long` sees the same storage. CoreLib's 64-bit Interlocked InternalCalls (ExchangeAdd64, Exchange,
// CompareExchange) get Wasm bodies over the Int64 location. The x86 CLR runs the same DLL as the oracle; Node and
// Edge must return its values and must diagnose (status -2) any Reject* kernels.
const { evidence, oracle, files } = prepareOracleStage("stage-434-static-int64-cells", "static-int64-cells",
    "bin/Release/net10.0/StaticInt64Cells.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " static Int64 cell results from the x86 CLR " + oracle.runtime +
    " (Interlocked over static long fields, array elements and instance fields).");

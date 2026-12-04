import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 432 (#329 lane A): `fixed (char* p = span)` over a Span<char> that only ever holds native memory
// (stackalloc, or Span<char>(void*, int)) pins to the span's linear-memory address, and ReadOnlySpan<char>(void*, int)
// is a read-only native view: CoreLib's Interop.Kernel32.GetMessage. The x86 CLR runs the same DLL as the oracle;
// Node and Edge must return its values and must diagnose (status -2) the Reject* kernel.
const { evidence, oracle, files } = prepareOracleStage("stage-432-native-span-pins", "native-span-pins",
    "bin/Release/net10.0/NativeSpanPins.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " native span pin results from the x86 CLR " + oracle.runtime +
    " (stackalloc pin, read-only native view, empty pin, run-time-checked mixed and copied pins; an array-only pin diagnosed).");

import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 437 (#329 lane A): Unsafe.AsPointer(ref MemoryMarshal.GetReference(span)) over a native Span<byte>, the shape
// of CoreLib's Number.NumberBuffer.DigitsPtr. A native-backed byte location yields its linear address, a default span
// the null pointer. The x86 CLR runs the same DLL as the oracle; Node and Edge must return its values.
const { evidence, oracle, files } = prepareOracleStage("stage-437-native-byte-pointers", "native-byte-pointers",
    "bin/Release/net10.0/NativeBytePointers.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " native byte pointer results from the x86 CLR " + oracle.runtime +
    " (Unsafe.AsPointer over native Span<byte> digits, as NumberBuffer.DigitsPtr).");

import assert from "node:assert/strict";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 377 (issue #356, #329 lane A): nested struct fields through a native address (decision 0071). A static
// struct field that IL addresses lives in linear memory, and `ldflda`/`ldfld`/`stfld` on a nested struct field there
// must read and write the whole nested struct. Before the fix the read was one i32 load and the nested fields read 0.
// The x86 CLR runs the same DLL as the oracle; Node and Edge must return its values.
const { evidence, oracle, files } = prepareOracleStage("stage-377-native-nested-fields", "native-nested-fields",
    "bin/Release/netstandard2.0/NativeNestedFields.dll");

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " nested-struct field results from the x86 CLR " + oracle.runtime +
    " (static copies, nested writes and whole-struct stores through static addresses, a fixed-buffer struct, instance and array controls).");

import assert from "node:assert/strict";
import { runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 422 (issue #380, #329 lane C2): fields of blittable structs defined in another bundle assembly, as
// WinForms reaches its CsWin32 structs in System.Windows.Forms.Primitives. Reads and writes through S* (decision
// 0071's p->F) and stores into address-taken struct locals (#343), including WinForms'
// WindowClass.RegisterClass shape and a stored static field value. The x86 CLR runs the same DLLs as the
// oracle; Edge must return its values and must diagnose (status -2) the Reject* kernels.
const { evidence, oracle, files } = prepareOracleStage("stage-422-cross-assembly-native-fields", "cross-assembly-native-fields",
    "bin/Release/netstandard2.0/CrossAssemblyNativeFields.dll");

const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.equal(edge.length, oracle.cases.length);
writeOracleResults(evidence, oracle, version, edge);
console.log("Edge " + version + " matched " + edge.length + " cross-assembly native field results from the x86 CLR " +
    oracle.runtime + " (WinForms' RegisterClass shape, a stored static field, p->F reads, writes and nested fields; a conditional store diagnosed).");

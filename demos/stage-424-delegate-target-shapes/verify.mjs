import assert from "node:assert/strict";
import { runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 424 (#329 lane C2): delegate targets the WinForms census stopped at with "delegate target (ldftn)".
// CoreLib's LowLevelLock type initializer builds a Func<object, bool> over an open static method, and
// GdiPlus' PInvokeGdiPlus type initializer has a DllImportResolver lambda (string, Assembly,
// DllImportSearchPath?). The x86 CLR runs the same DLL as the oracle; Edge must return its values.
const { evidence, oracle, files } = prepareOracleStage("stage-424-delegate-target-shapes", "delegate-target-shapes",
    "bin/Release/net10.0/DelegateTargetShapes.dll");

const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.equal(edge.length, oracle.cases.length);
writeOracleResults(evidence, oracle, version, edge);
console.log("Edge " + version + " matched " + edge.length + " delegate-target results from the x86 CLR " +
    oracle.runtime + " (LowLevelLock's Func<object, bool>, Boolean Func results, DllImportResolver, the GdiPlus initializer).");

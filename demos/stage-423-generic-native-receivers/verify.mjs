import assert from "node:assert/strict";
import { runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 423 (issue #401 row 2, #329 lane C2): a value-type instance call whose receiver is a native pointer
// loaded from a field of a generic class instantiated over an interface (WinForms'
// StandardDispatch<IAccessible.Interface>._typeInfo->AddRef()), with the struct defined in another bundle
// assembly. The x86 CLR runs the same DLLs as the oracle; Edge must return its values.
const { evidence, oracle, files } = prepareOracleStage("stage-423-generic-native-receivers", "generic-native-receivers",
    "bin/Release/net10.0/GenericNativeReceivers.dll");

const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.equal(edge.length, oracle.cases.length);
writeOracleResults(evidence, oracle, version, edge);
console.log("Edge " + version + " matched " + edge.length + " generic native-receiver results from the x86 CLR " +
    oracle.runtime + " (StandardDispatch<T> over an interface and a class, ITypeInfo from another assembly).");

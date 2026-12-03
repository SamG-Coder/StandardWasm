import assert from "node:assert/strict";
import { runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { prepareOracleStage, writeOracleResults } from "../../scripts/oracle-stage.mjs";

// Stage 504 (#329, decision 0156): static abstract and static virtual interface members called on a
// closed type argument (`constrained. T; call INumber<T>.Min`), as generic math does. The call
// resolves to the closed type's own implementation, or to the interface's default body. The x86
// CLR runs the same DLL as the oracle; Edge must return its values and must diagnose (status -2)
// the Reject* kernels.
const { evidence, oracle, files } = prepareOracleStage("stage-504-static-virtual-math", "static-virtual-math",
    "bin/Release/net10.0/StaticVirtualMath.dll");

const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.equal(edge.length, oracle.cases.length);
writeOracleResults(evidence, oracle, version, edge);
const diagnosed = oracle.cases.filter(test => test.rejected).length;
console.log("Edge " + version + " matched " + (edge.length - diagnosed) +
    " generic-math results from the x86 CLR " + oracle.runtime +
    " (INumber Min/Max on char, int and uint, MinValue/MaxValue, operators, One, explicit, implicit and default" +
    " static virtual bodies, generic parser structs, generic static abstract methods); " + diagnosed +
    " more-specific interface default diagnosed.");

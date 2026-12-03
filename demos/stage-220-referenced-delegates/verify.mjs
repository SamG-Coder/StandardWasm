import assert from "node:assert/strict";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { root, run } from "../../scripts/toolchain.mjs";
import { runBundleCases, runBundleCasesInEdge } from "../../scripts/edge-page.mjs";
import { writeOracleResults } from "../../scripts/oracle-stage.mjs";
import { runOn32BitClr, wasm32Runtime } from "../../scripts/runtime-packs.mjs";

// Stage 220 (issue #256, decision 0091): delegate TypeDefs declared in a referenced assembly,
// reached through a TypeRef (including a nested one over value-type wrappers). The app constructs
// and invokes them, passes them to the dependency, and invokes ones the dependency constructs. The
// x86 CLR runs the same DLLs as the oracle; Node and Edge must return its values and must diagnose
// (status -2) the Reject* kernels.
const stage = join(root, "demos", "stage-220-referenced-delegates");
const compiler = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
if (!existsSync(compiler)) throw Error("Build the self-hosted compiler with npm test first.");
const output = join(root, "artifacts", "referenced-delegates");
mkdirSync(output, { recursive: true });
const evidence = mkdtempSync(join(output, "run-"));

run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
const fixture = join(stage, "Fixture", "bin", "Release", "netstandard2.0", "ReferencedDelegateFixture.dll");
const dependency = join(stage, "Fixture", "bin", "Release", "netstandard2.0", "ReferencedDelegateDependency.dll");
runOn32BitClr(wasm32Runtime(), join(stage, "Oracle"), join(stage, "Oracle", "bin", "Release", "net10.0", "Oracle.dll"),
    [evidence, fixture, dependency]);
const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
assert.equal(oracle.process, "X86");
const files = [compiler, ...oracle.files].map(path => readFileSync(path));

const node = await runBundleCases(files[0], files.slice(1), oracle.cases);
const { version, results: edge } = await runBundleCasesInEdge(files, oracle.cases);
assert.deepEqual(edge, node);
writeOracleResults(evidence, oracle, version, node, true);
console.log("Node " + process.version + " and Edge " + version + " matched " + node.length +
    " referenced-assembly delegate results from the x86 CLR " + oracle.runtime +
    " (TypeRef delegates in both directions, nested value-type callbacks, dependency and generic-lambda ldftn).");

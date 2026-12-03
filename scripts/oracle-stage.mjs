import assert from "node:assert/strict";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { root, run } from "./toolchain.mjs";
import { runOn32BitClr, wasm32Runtime } from "./runtime-packs.mjs";

// Shared setup of the stages whose expected values come from an x86 CLR oracle (owner concern on copied demo
// code, #329). It builds the stage's Fixture project, runs the stage's Oracle on the 32-bit CLR with a fresh
// evidence directory, checks that the oracle ran as an x86 process, and loads the compiler (the self-hosted one
// unless STANDARDWASM_COMPILER_PATH names another) followed by every file the oracle lists for the bundle.
//
//   const { stage, evidence, oracle, files } = prepareOracleStage("stage-424-delegate-target-shapes",
//       "delegate-target-shapes", "bin/Release/net10.0/DelegateTargetShapes.dll");
export function prepareOracleStage(stageName, outputName, fixtureDll) {
    const stage = join(root, "demos", stageName);
    const compiler = process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts", "StandardWasm.Compiler.wasm");
    if (!existsSync(compiler)) throw Error("Build the self-hosted compiler with npm test first.");
    const output = join(root, "artifacts", outputName);
    mkdirSync(output, { recursive: true });
    const evidence = mkdtempSync(join(output, "run-"));

    run("dotnet", ["build", "-c", "Release", join(stage, "Fixture")]);
    const fixture = join(stage, "Fixture", ...fixtureDll.split("/"));
    runOn32BitClr(wasm32Runtime(), join(stage, "Oracle"), join(stage, "Oracle", "bin", "Release", "net10.0", "Oracle.dll"),
        [evidence, fixture]);
    const oracle = JSON.parse(readFileSync(join(evidence, "oracle.json"), "utf8"));
    assert.equal(oracle.process, "X86");
    const files = [compiler, ...oracle.files].map(path => readFileSync(path));
    return { stage, evidence, oracle, files };
}

// The evidence file every oracle stage writes: the CLR's version and process, the engines that ran, and the
// results (Edge's, or Node's when Node also ran and matched).
export function writeOracleResults(evidence, oracle, edgeVersion, results, withNode = false) {
    const record = withNode
        ? { runtime: oracle.runtime, clrProcess: oracle.process, node: process.version, edge: edgeVersion, results }
        : { runtime: oracle.runtime, clrProcess: oracle.process, edge: edgeVersion, results };
    writeFileSync(join(evidence, "results.json"), JSON.stringify(record, null, 2) + "\n");
}

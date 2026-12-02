import { createHash } from "node:crypto";
import { readdirSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { runOn32BitClr } from "../../scripts/runtime-packs.mjs";
import { run } from "../../scripts/toolchain.mjs";

// Stages 370-372 (#329 lane C). Owner direction: routine checks must not open windows on the
// desktop. Each stage's Windows x86 oracle (hidden windows only) is recorded once and checked in as
// <stage>/oracle.json. STANDARDWASM_RECORD_ORACLE=1 re-records it on Windows. The recording carries
// a hash of the fixture's C# sources, including linked files, so a stale recording fails instead
// of comparing a changed fixture against old Windows results. Hashing the sources rather than the
// DLL keeps the check independent of the worktree path that the build embeds.
export function fixtureSourceHash(fixtureDirectory, inputs = []) {
    const project = readdirProject(fixtureDirectory);
    const text = readFileSync(project, "utf8");
    const linked = [...text.matchAll(/<Compile Include="([^"]+)"/g)].map(match => resolve(fixtureDirectory, match[1]));
    // A referenced library's sources count too (Stage 373's wrappers live in library A).
    const referenced = [...text.matchAll(/<ProjectReference Include="([^"]+)"/g)]
        .flatMap(match => readdirSources(dirname(resolve(fixtureDirectory, match[1]))));
    const own = [...readdirSources(fixtureDirectory), ...referenced];
    const hash = createHash("sha256");
    // Oracle inputs (such as an operation list) count too.
    for (const path of [...own, ...linked, ...inputs].map(path => resolve(path)).sort((a, b) => a.localeCompare(b)))
        hash.update(path.slice(path.lastIndexOf("demos")).replaceAll("\\", "/")).update("\0")
            .update(readFileSync(path, "utf8").replace(/\r\n/g, "\n")).update("\0");
    return hash.digest("hex");
}

function readdirProject(directory) {
    const name = readdirSync(directory).find(entry => entry.endsWith(".csproj"));
    if (!name) throw Error("No fixture project in " + directory);
    return join(directory, name);
}

function readdirSources(directory) {
    return readdirSync(directory).filter(entry => entry.endsWith(".cs")).map(entry => join(directory, entry));
}

// Builds the fixture and returns { oracle, fixture } with the fixture DLL bytes. inputs are files the
// oracle reads, passed to it before the output path and hashed with the sources.
export function recordedOracle(stage, fixtureName, runtime, inputs = []) {
    const fixtureDirectory = join(stage, "Fixture");
    run("dotnet", ["build", "-c", "Release", fixtureDirectory]);
    const fixturePath = join(fixtureDirectory, "bin/Release/net10.0", fixtureName + ".dll");
    const recordingPath = join(stage, "oracle.json");
    const sources = fixtureSourceHash(fixtureDirectory, inputs);
    if (process.env.STANDARDWASM_RECORD_ORACLE === "1") {
        const scratch = join(dirname(stage), "..", "artifacts", "oracle-" + fixtureName + ".json");
        runOn32BitClr(runtime, join(stage, "Oracle"), join(stage, "Oracle/bin/Release/net10.0/Oracle.dll"), [...inputs, scratch]);
        const { assembly, ...recorded } = JSON.parse(readFileSync(scratch, "utf8"));
        writeFileSync(recordingPath, JSON.stringify({ fixtureSources: sources, ...recorded }, null, 1) + "\n");
    }
    const oracle = JSON.parse(readFileSync(recordingPath, "utf8"));
    if (oracle.fixtureSources !== sources)
        throw Error(`The ${fixtureName} fixture changed since its Windows oracle was recorded. ` +
            "Re-record it on Windows x86 with STANDARDWASM_RECORD_ORACLE=1.");
    return { oracle, fixture: readFileSync(fixturePath) };
}

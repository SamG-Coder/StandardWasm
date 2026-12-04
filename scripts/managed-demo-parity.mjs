import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { withEdgePage } from "./edge-page.mjs";
import { createMonitorHost } from "../demos/stage-74-executable-entry/resource-host.mjs";
import { createRuntimeHashHost } from "./runtime-hash-host.mjs";
import { runOn32BitClr, wasm32Runtime } from "./runtime-packs.mjs";
import { root } from "./toolchain.mjs";

export const isRelease = () => process.env.STANDARDWASM_RELEASE === "1" || process.argv.includes("--release");

export async function verifyManagedDemo(stageName) {
    const stage = join(root, "demos", stageName);
    const evidence = join(root, "artifacts", stageName);
    mkdirSync(evidence, { recursive: true });
    const oraclePath = join(evidence, "oracle.json");
    runOn32BitClr(wasm32Runtime(), join(stage, "Oracle/Oracle.csproj"),
        join(stage, "Oracle/bin/Release/net10.0/Oracle.dll"), [oraclePath]);
    const oracle = JSON.parse(readFileSync(oraclePath, "utf8"));
    const compiler = readFileSync(process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm"));
    const assembly = readFileSync(oracle.assembly);
    const images = [assembly, ...(oracle.dependencies ?? []).map(path => readFileSync(path))];
    const bundle = Buffer.concat(images.flatMap(image => {
        const header = Buffer.alloc(4);
        header.writeUInt32LE(image.length);
        return [header, image];
    }));

    async function verify(compiler, bundle, cases, createMonitor, createRuntimeHashHost) {
        const { instance: { exports: tool } } = await WebAssembly.instantiate(compiler);
        function upload(bytes) {
            const array = tool.CreateBytes(bytes.length);
            for (let i = 0; i < bytes.length; i++) tool.SetByte(array, i, bytes[i]);
            return array;
        }
        const input = upload(new Uint8Array(bundle));
        const output = tool.CreateBytes(2 << 20);
        const diagnostic = tool.CreateDiagnostic();
        const outcomes = [];
        for (const { name, row, expected, memory, monitor, referenceIdentity, trap } of cases) {
            const manifest = Uint8Array.from([0, 0, 0, 0, 3, 0, 0, 0, 114, 117, 110]);
            new DataView(manifest.buffer).setUint32(0, row, true);
            const length = tool.CompileBundleDetailed(input, upload(manifest), output, diagnostic);
            if (length <= 0) {
                const location = [0, 1, 2].map(i => tool.ReadDiagnostic(diagnostic, i));
                outcomes.push({ name, expected, status: length, location });
                continue;
            }
            const bytes = Uint8Array.from({ length }, (_, i) => tool.ReadByte(output, i));
            const module = await WebAssembly.compile(bytes);
            const declarations = WebAssembly.Module.imports(module);
            const imports = {};
            const allowed = [];
            if (memory) {
                allowed.push("standardwasm:resources/memory/memory");
                imports["standardwasm:resources"] = { memory: new WebAssembly.Memory({ initial: 1 }) };
            }
            if (monitor) {
                allowed.push("standardwasm:threading/changeMonitorDepth/function");
                imports["standardwasm:threading"] = createMonitor();
            }
            // Decisions 0162/0163: a module that hashes strings or objects imports `standardwasm:runtime` identityHash and
            // stringHashSeed; the shared host supplies them (a random per-instance Marvin seed, as CoreCLR's is per process).
            const runtimeNames = declarations.filter(item => item.module === "standardwasm:runtime" && item.kind === "function" &&
                (item.name === "identityHash" || item.name === "stringHashSeed")).map(item => item.name);
            if (runtimeNames.length) {
                const hashes = createRuntimeHashHost();
                imports["standardwasm:runtime"] = {};
                for (const name of runtimeNames) {
                    allowed.push("standardwasm:runtime/" + name + "/function");
                    imports["standardwasm:runtime"][name] = hashes[name];
                }
            }
            const requested = declarations.map(item => item.module + "/" + item.name + "/" + item.kind).sort();
            allowed.sort();
            if (requested.length !== allowed.length || requested.some((item, index) => item !== allowed[index]))
                throw Error(name + " has unexpected host imports");
            const instance = await WebAssembly.instantiate(module, imports);
            let value;
            try {
                value = instance.exports.run();
            } catch (error) {
                if (!trap || !(error instanceof WebAssembly.RuntimeError)) throw error;
                outcomes.push({ name, expected, trapped: true });
                continue;
            }
            // GC references cross the engine boundary as opaque identity-bearing values.
            if (referenceIdentity) {
                const other = await WebAssembly.instantiate(module, imports);
                const isolated = value !== null && value === instance.exports.run() && value !== other.exports.run();
                outcomes.push({ name, expected, result: isolated ? 1 : 0 });
            } else {
                outcomes.push({ name, expected, result: value });
            }
        }
        return outcomes;
    }

    // Owner direction (#316, decision 0102): per-change runs verify in Edge, the shipping engine.
    // A release (STANDARDWASM_RELEASE=1 or --release) also compiles and runs every case in Node
    // and requires the two engines to agree.
    const node = isRelease() ? await verify(compiler, bundle, oracle.cases, createMonitorHost, createRuntimeHashHost) : undefined;
    await withEdgePage({ "/compiler": compiler, "/bundle": bundle }, async (page, browser) => {
        const edge = await page.evaluate(async ({ source, cases, monitorSource, hashSource }) => {
            const inputs = await Promise.all(["/compiler", "/bundle"].map(async path =>
                (await fetch(path)).arrayBuffer()));
            const createMonitor = (0, eval)("(" + monitorSource + ")");
            const createHashes = (0, eval)("(" + hashSource + ")");
            return (0, eval)("(" + source + ")")(...inputs, cases, createMonitor, createHashes);
        }, { source: verify.toString(), cases: oracle.cases, monitorSource: createMonitorHost.toString(),
            hashSource: createRuntimeHashHost.toString() });
        const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");
        const result = { compiler: sha256(compiler), assembly: sha256(assembly), clr: oracle.runtime,
            node: node ? process.version : null, edge: browser.version(), outcomes: edge };
        writeFileSync(join(evidence, "results.json"), JSON.stringify(result, null, 2) + "\n");
        if (node) assert.deepEqual(edge, node);
        for (const [index, test] of edge.entries()) {
            const rejection = oracle.cases[index].rejection;
            if (rejection) {
                assert.equal(test.status, rejection.status, JSON.stringify(test));
                assert.deepEqual(test.location, rejection.location, JSON.stringify(test));
            } else if (oracle.cases[index].trap) {
                assert.equal(test.trapped, true, JSON.stringify(test));
            } else {
                assert.equal(test.result, test.expected, JSON.stringify(test));
            }
        }
        console.log(JSON.stringify(result));
    });
}

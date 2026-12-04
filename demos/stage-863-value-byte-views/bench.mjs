// Decision 0238 amendment (Stage 863): the cost of byte views to other byte accesses. Once a module has a byte view of a value
// cell, every writable byte location access goes through the byte projection helper, which tests for the view's owner kind.
// ByteWrites and ByteWritesWithView run the same 2M byte location writes and reads (Rounds(256)); only the second module has a
// view. Run `node demos/stage-863-value-byte-views/verify.mjs` first (it writes the oracle), then this, in Edge.
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { withEdgePage } from "../../scripts/edge-page.mjs";
import { root } from "../../scripts/toolchain.mjs";

const oracle = JSON.parse(readFileSync(join(root, "artifacts/stage-863-value-byte-views/oracle.json"), "utf8"));
const compiler = readFileSync(process.env.STANDARDWASM_COMPILER_PATH || join(root, "artifacts/StandardWasm.Compiler.wasm"));
const bundle = Buffer.concat([oracle.assembly, ...oracle.dependencies].map(path => readFileSync(path)).flatMap(image => {
    const header = Buffer.alloc(4);
    header.writeUInt32LE(image.length);
    return [header, image];
}));
const cases = oracle.cases.filter(item => item.name === "ByteWrites" || item.name === "ByteWritesWithView");
const rounds = Number(process.env.BENCH_ROUNDS || 15);

async function measure(compiler, bundle, cases, rounds) {
    const { instance: { exports: tool } } = await WebAssembly.instantiate(compiler);
    const upload = bytes => { const a = tool.CreateBytes(bytes.length); for (let i = 0; i < bytes.length; i++) tool.SetByte(a, i, bytes[i]); return a; };
    const input = upload(new Uint8Array(bundle));
    const output = tool.CreateBytes(2 << 20), diagnostic = tool.CreateDiagnostic();
    const runs = [];
    for (const { name, row, expected } of cases) {
        const manifest = Uint8Array.from([0, 0, 0, 0, 3, 0, 0, 0, 114, 117, 110]);
        new DataView(manifest.buffer).setUint32(0, row, true);
        const length = tool.CompileBundleDetailed(input, upload(manifest), output, diagnostic);
        const bytes = Uint8Array.from({ length }, (_, i) => tool.ReadByte(output, i));
        const imports = { "standardwasm:resources": { memory: new WebAssembly.Memory({ initial: 1 }) } };
        runs.push({ name, expected, exports: (await WebAssembly.instantiate(bytes, imports)).instance.exports, times: [] });
    }
    // Interleave the two modules so drift affects both alike; three warm-up rounds are discarded.
    for (let round = 0; round < rounds + 3; round++)
        for (const run of runs) {
            const start = performance.now();
            const value = run.exports.run();
            const time = performance.now() - start;
            if (value !== run.expected) throw Error(run.name + " returned " + value);
            if (round >= 3) run.times.push(time);
        }
    return runs.map(({ name, times }) => {
        times.sort((a, b) => a - b);
        return { name, medianMs: Number(times[times.length >> 1].toFixed(2)), minMs: Number(times[0].toFixed(2)) };
    });
}

await withEdgePage({ "/compiler": compiler, "/bundle": bundle }, async (page, browser) => {
    const results = await page.evaluate(async ({ source, cases, rounds }) => {
        const [compiler, bundle] = await Promise.all(["/compiler", "/bundle"].map(async path => (await fetch(path)).arrayBuffer()));
        return (0, eval)("(" + source + ")")(compiler, bundle, cases, rounds);
    }, { source: measure.toString(), cases, rounds });
    const [plain, viewed] = results;
    console.log(JSON.stringify({ edge: browser.version(), rounds, results,
        ratio: Number((viewed.medianMs / plain.medianMs).toFixed(3)) }));
});

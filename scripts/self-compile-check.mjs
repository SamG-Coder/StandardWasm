// The self-compile fixed point (decision 0004) in headless Edge, outside npm test:
//   node scripts/self-compile-check.mjs [--compiler=artifacts/BootstrapLibrary.wasm]
// The compiler module (built on the CLR by `npm run compile` from Stage 13's BootstrapLibrary.dll) compiles
// that same DLL in Edge; the result must equal the CLR-built module byte for byte, and the generation it
// produced must compile the DLL to the same bytes again. Prints both generations' compile times. The page
// is headless and always closed.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { chromium } from "playwright-core";
import { root } from "./toolchain.mjs";

const option = (name, fallback) => process.argv.find(arg => arg.startsWith("--" + name + "="))?.split("=")[1] ?? fallback;
const compiler = readFileSync(resolve(root, option("compiler", "artifacts/BootstrapLibrary.wasm")));
const dll = readFileSync(resolve(root, "demos/stage-13-complete-bootstrap/bin/Release/netstandard2.0/BootstrapLibrary.dll"));

// The same export manifest the CLR driver builds (tools/PortableCompiler.Driver): every public static
// method of BootstrapLibrary.CompilerExports, as (u32 MethodDef row, u32 length, ASCII name).
async function manifestOf() {
    const { spawnSync } = await import("node:child_process");
    const project = resolve(root, "tools/PortableCompiler.Driver");
    assert.equal(spawnSync("dotnet", ["build", "-c", "Release", "-v", "q", project], { stdio: "inherit" }).status, 0);
    const run = spawnSync("dotnet", [resolve(project, "bin/Release/net10.0/PortableCompiler.Driver.dll"), "--manifest",
        resolve(root, "demos/stage-13-complete-bootstrap/bin/Release/netstandard2.0/BootstrapLibrary.dll"), "BootstrapLibrary.CompilerExports"],
        { encoding: "buffer" });
    assert.equal(run.status, 0, String(run.stderr));
    return run.stdout;
}
const manifest = await manifestOf();

async function generations() {
    const fetchBytes = async path => new Uint8Array(await (await fetch(path)).arrayBuffer());
    const [compiler, dll, manifest] = await Promise.all(["/compiler.wasm", "/dll", "/manifest"].map(fetchBytes));
    const times = [];
    async function compileWith(bytes) {
        const { instance: { exports: c } } = await WebAssembly.instantiate(bytes);
        const upload = data => { const a = c.CreateBytes(data.length); for (let i = 0; i < data.length; i++) c.SetByte(a, i, data[i]); return a; };
        const image = upload(dll), entries = upload(manifest);
        let capacity = 1 << 24;
        for (;;) {
            const output = c.CreateBytes(capacity);
            const t = performance.now();
            const length = c.CompileModule(image, entries, output);
            times.push(performance.now() - t);
            if (length === -3) { capacity *= 2; continue; }
            if (length <= 0) throw Error("CompileModule returned " + length);
            return Uint8Array.from({ length }, (_, i) => c.ReadByte(output, i));
        }
    }
    const same = (a, b) => a.length === b.length && a.every((value, i) => value === b[i]);
    const second = await compileWith(compiler);
    const third = await compileWith(second);
    return { secondSame: same(second, compiler), thirdSame: same(third, compiler), length: compiler.length, times };
}

const browser = await chromium.launch({ channel: "msedge", headless: true });
try {
    const page = await browser.newPage();
    const assets = new Map([["/compiler.wasm", compiler], ["/dll", dll], ["/manifest", manifest], ["/", Buffer.from("<!doctype html><title>self</title>")]]);
    await page.route("http://self.local/**", route => {
        const body = assets.get(new URL(route.request().url()).pathname);
        return body ? route.fulfill({ body, contentType: route.request().url().endsWith("/") ? "text/html" : "application/octet-stream" })
            : route.fulfill({ status: 404 });
    });
    await page.goto("http://self.local/");
    const result = await page.evaluate(generations);
    assert.ok(result.secondSame, "the Edge-compiled compiler differs from the CLR-built one");
    assert.ok(result.thirdSame, "the next generation differs");
    console.log(`self-compile fixed point in Edge ${browser.version()}: ${result.length} bytes, generations equal; ` +
        `compile ${result.times.map(t => Math.round(t)).join(" ms, ")} ms`);
} finally {
    await browser.close();
}

import { chromium } from "playwright-core";

// Shared headless Edge harness for demo runners (owner concern on copied demo code, #329). Every runner that
// checks compiled modules in the browser used to repeat the same launch, local route, page and cleanup block.
//
//   withEdgePage(files, body)          launches Edge, answers http://127.0.0.1/ with an empty page and serves
//                                      `files` (an array, at /0 .. /n-1, or an object keyed by path), calls
//                                      body(page, browser) and always closes the browser.
//   runBundleCasesInEdge(files, cases) runs runBundleCases in the page with files[0] as the compiler and the
//                                      rest as the bundle images; returns { version, results }.
//   runBundleCases(compiler, images, cases)
//                                      the in-page case runner the single-export stages share: it packs the
//                                      images into one bundle, compiles each case's row with
//                                      CompileBundleDetailed, requires -2 for a rejected case, and otherwise
//                                      instantiates the module (with fresh imported memories) and compares
//                                      run() with the CLR's expected text. It is serialized into the page, so
//                                      it must not reference anything outside its own body.
export async function withEdgePage(files, body) {
    const browser = await chromium.launch({ channel: "msedge" });
    try {
        const page = await browser.newPage();
        await page.route("http://127.0.0.1/**", route => {
            const path = new URL(route.request().url()).pathname;
            const asset = Array.isArray(files) ? (path === "/" ? undefined : files[Number(path.slice(1))]) : files[path];
            return asset ? route.fulfill({ contentType: "application/octet-stream", body: asset }) :
                route.fulfill({ contentType: "text/html", body: "<!doctype html>" });
        });
        await page.goto("http://127.0.0.1/");
        return await body(page, browser);
    } finally {
        await browser.close();
    }
}

export async function runBundleCasesInEdge(files, cases) {
    return withEdgePage(files, async (page, browser) => {
        const results = await page.evaluate(async ({ cases, count, source }) => {
            const bytes = await Promise.all(Array.from({ length: count }, async (_, i) => (await fetch("/" + i)).arrayBuffer()));
            return (0, eval)("(" + source + ")")(bytes[0], bytes.slice(1), cases);
        }, { cases, count: files.length, source: runBundleCases.toString() });
        return { version: browser.version(), results };
    });
}

export async function runBundleCases(compiler, images, cases) {
    const { instance: { exports: build } } = await WebAssembly.instantiate(compiler);
    const capacity = 1 << 22;
    const output = build.CreateBytes(capacity);
    const location = build.CreateDiagnostic();
    function upload(bytes) {
        const array = build.CreateBytes(bytes.length);
        for (let i = 0; i < bytes.length; i++) build.SetByte(array, i, bytes[i]);
        return array;
    }
    const parts = images.map(image => new Uint8Array(image));
    const packed = new Uint8Array(parts.reduce((size, part) => size + 4 + part.length, 0));
    let offset = 0;
    for (const part of parts) {
        new DataView(packed.buffer).setUint32(offset, part.length, true);
        packed.set(part, offset + 4);
        offset += 4 + part.length;
    }
    const bundle = upload(packed);
    const results = [];
    for (const test of cases) {
        const bytes = new Uint8Array(11);
        new DataView(bytes.buffer).setUint32(0, test.row, true);
        bytes[4] = 3;
        bytes.set([0x72, 0x75, 0x6e], 8);
        const status = build.CompileBundleDetailed(bundle, upload(bytes), output, location);
        if (test.rejected) {
            if (status !== -2) throw Error(test.name + " must be diagnosed (-2) but returned " + status);
            results.push({ name: test.name, value: "diagnosed" });
            continue;
        }
        if (status < 1 || status > capacity)
            throw Error(test.name + " returned " + status + " at " + [0, 1, 2].map(i => build.ReadDiagnostic(location, i)));
        const code = Uint8Array.from({ length: status }, (_, i) => build.ReadByte(output, i));
        const module = await WebAssembly.compile(code);
        // Native frame slots live in the imported linear memory.
        const imports = {};
        for (const entry of WebAssembly.Module.imports(module)) {
            if (entry.kind !== "memory") throw Error(test.name + " imports " + entry.module + "!" + entry.name);
            (imports[entry.module] ??= {})[entry.name] = new WebAssembly.Memory({ initial: 1 });
        }
        const instance = await WebAssembly.instantiate(module, imports);
        let value;
        try { value = String(instance.exports.run()); }
        catch (error) { throw Error(test.name + " trapped: " + error.message); }
        if (value !== test.expected) throw Error(test.name + " returned " + value + ", the CLR " + test.expected);
        results.push({ name: test.name, value });
    }
    return results;
}

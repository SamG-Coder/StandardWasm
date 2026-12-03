import { chromium } from "playwright-core";
import { serveLaunch } from "../demos/stage-74-executable-entry/launch-server.mjs";

// Shared Edge harness for the stages that run a compiled module on the browser launch host (owner concern on
// copied demo code, #329). Those runners used to repeat the same block: start the Stage 74 launch server, launch
// headless Edge, optionally answer *.dll requests from the stage's own images, open the launch page and close
// both the browser and the server whatever happens.
//
//   await withLaunchPage(compiler, assets, async (page, browser, server) => { ... }, pageOptions);
//
// `compiler` is what serveLaunch serves as the compiler (a path or bytes). `assets` is a Map from URL path to
// bytes for *.dll requests, or null when the page fetches nothing else. Requests for other .dll paths go on to
// the launch server. `pageOptions` (optional) goes to browser.newPage, for example a viewport.
//
// Every page also gets globalThis.compileFixtureBundle (below), so an in-page exercise compiles its fixture
// without repeating the upload, packing and manifest code.
export async function withLaunchPage(compiler, assets, body, pageOptions) {
    const server = await serveLaunch(0, compiler);
    let browser;
    try {
        browser = await chromium.launch({ channel: "msedge" });
        const page = await browser.newPage(pageOptions);
        await installFixtureCompiler(page);
        if (assets)
            await page.route("**/*.dll", route => {
                const bytes = assets.get(new URL(route.request().url()).pathname);
                return bytes ? route.fulfill({ body: bytes, contentType: "application/octet-stream" }) : route.continue();
            });
        await page.goto(server.url);
        return await body(page, browser, server);
    } finally {
        await browser?.close();
        await server.close();
    }
}

// Defines globalThis.compileFixtureBundle in every document the page loads from now on. withLaunchPage does this;
// a runner that opens its own page calls it before page.goto.
export function installFixtureCompiler(page) {
    return page.addInitScript({ content: "globalThis.compileFixtureBundle = " + compileFixtureBundle.toString() + ";" });
}

// Runs inside the page (it is installed from its source text, so it may use nothing from this module).
// Instantiates the compiler, uploads the images as one length-prefixed bundle (images[0] is the fixture that
// the exports come from), builds the export manifest from `names` and compiles with CompileBundleDetailed.
// A manifest record is the name's metadata row (u32, whatever FindRow reports: like the runners this replaced,
// it is not checked here), the UTF-8 length (u32) and the UTF-8 name. A status outside 1..capacity throws with
// the diagnostic location. The helpers are returned for exercises that look up or upload more afterwards.
export async function compileFixtureBundle(compilerBytes, images, names) {
    const { instance: { exports: tool } } = await WebAssembly.instantiate(compilerBytes);
    const encoder = new TextEncoder();
    function upload(bytes) {
        const target = tool.CreateBytes(bytes.length);
        for (let i = 0; i < bytes.length; i++) tool.SetByte(target, i, bytes[i]);
        return target;
    }
    const packed = new Uint8Array(images.reduce((size, image) => size + 4 + image.length, 0));
    let offset = 0;
    for (const image of images) {
        new DataView(packed.buffer).setUint32(offset, image.length, true);
        packed.set(image, offset + 4);
        offset += 4 + image.length;
    }
    const bundle = upload(packed), source = upload(images[0]);
    const row = name => tool.FindRow(source, upload(encoder.encode(name)));
    function manifest(exports) {
        const parts = exports.map(name => {
            const bytes = encoder.encode(name), record = new Uint8Array(8 + bytes.length);
            const view = new DataView(record.buffer);
            view.setUint32(0, row(name), true);
            view.setUint32(4, bytes.length, true);
            record.set(bytes, 8);
            return record;
        });
        const all = new Uint8Array(parts.reduce((size, part) => size + part.length, 0));
        let at = 0;
        for (const part of parts) { all.set(part, at); at += part.length; }
        return upload(all);
    }
    const capacity = 1 << 22;
    const output = tool.CreateBytes(capacity), diagnostic = tool.CreateDiagnostic();
    const location = () => [0, 1, 2].map(index => tool.ReadDiagnostic(diagnostic, index));
    // Compiles another export list from the same bundle into the same output buffer and returns the raw status
    // (the module length, or a negative diagnostic status) without checking it.
    const compile = exports => tool.CompileBundleDetailed(bundle, manifest(exports), output, diagnostic);
    const count = compile(names);
    if (count < 1 || count > capacity) throw Error("Fixture compilation " + count + " at " + location());
    const module = new WebAssembly.Module(Uint8Array.from({ length: count }, (_, i) => tool.ReadByte(output, i)));
    return { tool, module, encoder, upload, source, row, location, compile, output, capacity };
}

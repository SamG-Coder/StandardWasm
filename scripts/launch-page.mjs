import { chromium } from "playwright-core";
import { serveLaunch } from "../demos/stage-74-executable-entry/launch-server.mjs";

// Shared Edge harness for the stages that run a compiled module on the browser launch host (owner concern on
// copied demo code, #329). Those runners used to repeat the same block: start the Stage 74 launch server, launch
// headless Edge, optionally answer *.dll requests from the stage's own images, open the launch page and close
// both the browser and the server whatever happens.
//
//   await withLaunchPage(compiler, assets, async (page, browser, server) => { ... });
//
// `compiler` is what serveLaunch serves as the compiler (a path or bytes). `assets` is a Map from URL path to
// bytes for *.dll requests, or null when the page fetches nothing else. Requests for other .dll paths go on to
// the launch server.
export async function withLaunchPage(compiler, assets, body) {
    const server = await serveLaunch(0, compiler);
    let browser;
    try {
        browser = await chromium.launch({ channel: "msedge" });
        const page = await browser.newPage();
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

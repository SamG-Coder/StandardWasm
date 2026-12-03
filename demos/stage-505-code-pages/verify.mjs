import assert from "node:assert/strict";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";
import { createCodePageRegistry } from "../stage-74-executable-entry/code-page-host.mjs";

// Stage 505 (lane E of #329, decision 0173): KERNEL32 WideCharToMultiByte and MultiByteToWideChar for the launch code pages,
// compared with the real kernel32 through the x86 CLR in Edge. Every case must match.

// Host-only contract, without compiling: best-fit mapping and the composition flags are located errors.
{
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, pinvoke: 0, memory };
    new DataView(memory.buffer).setUint16(64, 0x0100, true);
    const pages = createCodePageRegistry();
    assert.throws(() => pages["kernel32!WideCharToMultiByte"](state, 1252, 0, 64, 1, 128, 8, 0, 0), /best-fit/);
    assert.throws(() => pages["kernel32!WideCharToMultiByte"](state, 1252, 0x200, 64, 1, 128, 8, 0, 0), /not modelled/);
    assert.throws(() => pages["kernel32!MultiByteToWideChar"](state, 437, 4, 64, 1, 128, 8), /not modelled/);
    // CP_ACP, CP_OEMCP and CP_THREAD_ACP are UTF-8 in a launch (decision 0142), unlike a Windows install with a legacy ANSI page.
    new Uint8Array(memory.buffer, 256, 2).set([0xc3, 0xa9]);
    for (const alias of [0, 1, 3]) assert.equal(pages["kernel32!MultiByteToWideChar"](state, alias, 0, 256, 2, 320, 8), 1, "code page " + alias);
}

const stage = join(root, "demos", "stage-505-code-pages");
await verifyInEdge(prepareOracle(stage, "Fixture", "CodePagesFixture", "code-pages"), ["kernel32", "internalcall"], "code page conversion results");

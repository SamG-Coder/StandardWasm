import assert from "node:assert/strict";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { createActivationContexts } from "../stage-74-executable-entry/activation-context.mjs";
import { createFileRegistry } from "../stage-74-executable-entry/file-host.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";

// Stage 394 (issues #274 and #329, lane E, decision 0120): CreateActCtxW from a manifest file in the
// launch's Win32 mount, as ThemingScope.CreateActivationContext(Stream) does it for unchanged
// Application.EnableVisualStyles. The x86 CLR runs the fixture with the real kernel32 in a fresh
// temp directory per case. Edge runs it through the Stage 74 launch host, where the dedicated
// activation-context bindings and the typed file registry share the launch's mount.
const directory = String.raw`C:\Users\Guest\AppData\Local\Temp\stage394`;
const filesystem = { currentDirectory: directory, longPathMount: { root: directory, entries: [] } };

// Host-only contract, without compiling: XML the host can't classify is diagnosed, not guessed.
{
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, pinvoke: 0, memory };
    const view = new DataView(memory.buffer);
    const writeWide = (address, text) => {
        for (let i = 0; i < text.length; i++) view.setUint16(address + 2 * i, text.charCodeAt(i), true);
        view.setUint16(address + 2 * text.length, 0, true);
    };
    const files = createFileRegistry({ filesystem });
    writeWide(256, "other.xml");
    const file = files["kernel32!CreateFileW"](state, 256, 0x40000000, 7, 0, 1, 0x80, 0);
    const xml = new TextEncoder().encode("<configuration/>");
    new Uint8Array(memory.buffer).set(xml, 1024);
    files["kernel32!WriteFile"](state, file, 1024, xml.length, 0, 0);
    let error = 0;
    const contexts = createActivationContexts(memory, () => undefined, value => { error = value; }, filesystem);
    view.setUint32(512, 32, true);
    view.setUint32(516, 0, true);
    view.setUint32(520, 256, true);
    assert.throws(() => contexts.createActCtxW(512), /cannot tell how Windows would parse/);
    // Without a Win32 filesystem the file form fails with ERROR_NOT_SUPPORTED.
    assert.equal(createActivationContexts(memory, () => undefined, value => { error = value; }).createActCtxW(512), -1);
    assert.equal(error, 50);
}

const stage = join(root, "demos", "stage-394-activation-context-files");
await verifyInEdge(prepareOracle(stage, "Fixture", "ActivationFilesFixture", "activation-context-files"),
    ["kernel32"], "activation contexts from manifest files", { filesystem, production: true });

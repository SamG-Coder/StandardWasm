import assert from "node:assert/strict";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { createFileRegistry } from "../stage-74-executable-entry/file-host.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";

// Stage 393 (issues #274 and #329, lane E, decision 0119): KERNEL32 file creation, reads and writes
// in the launch's Win32 mount, with the declarations CoreLib's FileStream uses, compared with the
// real kernel32 through the x86 CLR in Edge. The oracle runs each case in a fresh temp directory;
// each Edge case gets a fresh launch whose mount's current directory is an empty temp directory.
const directory = String.raw`C:\Users\Guest\AppData\Local\Temp\stage393`;
const filesystem = { currentDirectory: directory, longPathMount: { root: directory, entries: [] } };

// Host-only contract, without compiling: what the mount doesn't model is diagnosed.
{
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, pinvoke: 0, memory };
    const files = createFileRegistry({ filesystem });
    new DataView(memory.buffer).setUint16(64, 0x61, true); // "a"
    assert.throws(() => files["kernel32!CreateFileW"](state, 64, 0x40000000, 0, 0, 1, 0x40000000, 0), /FILE_FLAG_OVERLAPPED/);
    assert.throws(() => files["kernel32!CreateFileW"](state, 64, 0x40000000, 0, 0, 1, 0x04000000, 0), /DELETE_ON_CLOSE/);
    assert.throws(() => files["kernel32!CreateFileW"](state, 64, 0x40000000, 0, 0, 1, 0x02000000, 0), /directories/);
    const handle = files["kernel32!CreateFileW"](state, 64, 0x40000000, 1, 0, 1, 0x80, 0);
    assert.notEqual(handle, -1);
    assert.throws(() => files["kernel32!GetFileInformationByHandleEx"](state, handle, 9, 128, 64), /information class 9/);
    // Without a Win32 filesystem the launch has no files.
    assert.equal(createFileRegistry()["kernel32!CreateFileW"](state, 64, 0x40000000, 0, 0, 1, 0x80, 0), -1);
    assert.equal(state.system, 50);
}

const stage = join(root, "demos", "stage-393-kernel32-mount-files");
await verifyInEdge(prepareOracle(stage, "Fixture", "MountFilesFixture", "kernel32-mount-files"),
    ["kernel32"], "KERNEL32 file results", { filesystem });

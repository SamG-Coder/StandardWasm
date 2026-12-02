import assert from "node:assert/strict";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { createKernel32Registry } from "../stage-74-executable-entry/kernel32-host.mjs";
import { createOleRegistry } from "../stage-74-executable-entry/ole-host.mjs";
import { createWindowState } from "../stage-74-executable-entry/window-state.mjs";
import { prepareOracle, verifyInEdge } from "./platform-cases.mjs";

// Stage 390 (issues #274 and #329, lane E, decision 0113): KERNEL32 process services (pseudo
// handles, IDs, clocks, thread error mode, critical sections, condition variables, events and
// waits, Sleep) and OLE32 apartment initialization through decision 0083 typed native imports,
// compared with the x86 CLR in Edge. Single-thread deadlocks and undefined misuse are explicit
// host errors, checked here first without compiling.
{
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, pinvoke: 0, memory };
    const kernel = createKernel32Registry({ windows: createWindowState() });
    const event = kernel["kernel32!CreateEventExW"](state, 0, 0, 0, 0);
    assert.throws(() => kernel["kernel32!WaitForSingleObject"](state, event, -1), /would wait forever/);
    assert.throws(() => kernel["qcall!WaitHandle_WaitOneCore"](state, event, -1, 0), /would wait forever/);
    assert.throws(() => kernel["kernel32!WaitForSingleObject"](state, -2, -1), /would wait forever/);
    assert.throws(() => kernel["kernel32!Sleep"](state, -1), /would wait forever/);
    assert.throws(() => kernel["kernel32!CreateEventExW"](state, 0, 64, 0, 0), /with a name is not supported/);
    assert.throws(() => kernel["kernel32!CreateEventExW"](state, 64, 0, 0, 0), /SECURITY_ATTRIBUTES/);
    assert.throws(() => kernel["kernel32!EnterCriticalSection"](state, 64), /did not initialize/);
    kernel["kernel32!InitializeCriticalSection"](state, 64);
    assert.throws(() => kernel["kernel32!LeaveCriticalSection"](state, 64), /does not own/);
    assert.throws(() => kernel["kernel32!SleepConditionVariableCS"](state, 128, 64, 10), /requires the thread to own/);
    kernel["kernel32!EnterCriticalSection"](state, 64);
    assert.throws(() => kernel["kernel32!SleepConditionVariableCS"](state, 128, 64, -1), /would wait forever/);
    assert.throws(() => kernel["kernel32!GetSystemTime"](state, 0), /access violation/);
    // The QCall waits share the kernel32 handle table and auto-reset rules.
    kernel["kernel32!SetEvent"](state, event);
    assert.equal(kernel["qcall!WaitHandle_WaitOneCore"](state, event, 0, 0), 0);
    assert.equal(kernel["qcall!WaitHandle_WaitOneCore"](state, event, 0, 0), 0x102);
    assert.throws(() => createOleRegistry()["ole32!OleUninitialize"](state), /without a matching OleInitialize/);
}

const stage = join(root, "demos", "stage-390-kernel32-process-services");
await verifyInEdge(prepareOracle(stage, "Fixture", "ProcessServicesFixture", "kernel32-process-services"),
    ["kernel32", "ole32", "internalcall"], "KERNEL32, OLE32 and runtime process-service results");

import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { runControlStage } from "../stage-497-button-control/controls-stage.mjs";

// Stage 633 (#329, lane C3b): the Stage 72 reference app's close on the browser host. The real app was
// recorded on Windows x86 on a private desktop (capture.mjs, recorded/) through Stage 401's three steps:
// typing "Ada", clicking Apply and WM_CLOSE. Stage 631's fixture goes through the same steps; on the
// Windows x86 CLR its frames, its window-lifetime messages from WM_CLOSE to the last WM_NCDESTROY, the
// windows left and the exit code equal the recording (the oracle checks them, and so does this runner),
// and Edge replays it through the Stage 74 host.
const stage = join(root, "demos/stage-633-reference-close");
await runControlStage("stage-633-reference-close", "ReferenceForm's close", { fixtureName: "ReferenceFrame" });

const reference = JSON.parse(readFileSync(join(stage, "recorded/reference-close.win-x86.json"), "utf8"));
const oracle = JSON.parse(readFileSync(join(stage, "oracle.json"), "utf8"));
const lifetime = new Set([0x0010, 0x0090, 0x0046, 0x0047, 0x0281, 0x0282, 0x0002, 0x0082, 0x0006, 0x0086, 0x0007, 0x0008, 0x001c, 0x0018]);
const at = oracle.operations.findIndex(({ call }) => call === "Close");
assert.deepEqual(oracle.operations[at + 1].expected,
    reference.close.filter(([, message]) => lifetime.has(message)).map(([window, message, wParam]) => [window, message, message === 7 || message === 8 ? 0 : wParam]),
    "the fixture's close messages must be the real reference app's");
assert.equal(oracle.operations[at].expected, reference.exitCode);
assert.equal(oracle.operations[at + 2].expected, reference.alive.reduce((mask, alive, index) => mask | (alive ? 1 << index : 0), 0));
console.log(`The fixture's close equals the real app's (${oracle.operations[at + 1].expected.length} lifetime messages, exit code ${reference.exitCode}, no window left), so Edge shows the reference close.`);

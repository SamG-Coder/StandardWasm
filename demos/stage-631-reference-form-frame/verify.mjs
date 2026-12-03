import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { runControlStage } from "../stage-497-button-control/controls-stage.mjs";

// Stage 631 (#329, lane C3b): the Stage 72 reference app's first frame on the browser host. The real
// app's frame was recorded on Windows x86 on a private desktop (capture.mjs, recorded/). The fixture
// rebuilds ReferenceForm's window tree on raw Win32 as WinForms does; on the Windows x86 CLR its
// frame equals the recording pixel for pixel (checked below), and Edge replays it through the Stage 74
// host, compared pixel for pixel by the shared control-stage runner.
const stage = join(root, "demos/stage-631-reference-form-frame");
await runControlStage("stage-631-reference-form-frame", "ReferenceForm's first frame", { fixtureName: "ReferenceFrame" });

const reference = JSON.parse(readFileSync(join(stage, "recorded/reference-frame.win-x86.json"), "utf8"));
const oracle = JSON.parse(readFileSync(join(stage, "oracle.json"), "utf8"));
const fixtureFrame = oracle.operations.find(({ call }) => call === "pixels").expected;
assert.deepEqual(fixtureFrame, reference.client.runs,
    "the fixture's Windows frame must equal the real reference app's recorded frame");
console.log(`The fixture's Windows frame equals the real app's (${reference.client.width} x ${reference.client.height}), so Edge shows the reference app's first frame.`);

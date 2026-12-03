import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { runControlStage } from "../stage-497-button-control/controls-stage.mjs";

// Stage 632 (#329, lane C3b): the Stage 72 reference app's interaction on the browser host. The real app's
// frames were recorded on Windows x86 on a private desktop (capture.mjs, recorded/): the first frame, after
// typing "Ada" into the TextBox, and after clicking Apply. Stage 631's fixture, which rebuilds ReferenceForm
// on raw Win32, goes through the same posted inputs; on the Windows x86 CLR each of its frames equals the
// recording (checked below), and Edge replays them through the Stage 74 host, pixel for pixel.
const stage = join(root, "demos/stage-632-reference-interaction");
await runControlStage("stage-632-reference-interaction", "ReferenceForm's interaction", { fixtureName: "ReferenceFrame" });

const reference = JSON.parse(readFileSync(join(stage, "recorded/reference-interaction.win-x86.json"), "utf8"));
const oracle = JSON.parse(readFileSync(join(stage, "oracle.json"), "utf8"));
const fixtureFrames = oracle.operations.filter(({ call }) => call === "pixels").map(({ expected }) => expected);
assert.equal(fixtureFrames.length, reference.frames.length);
for (const [index, frame] of reference.frames.entries())
    assert.deepEqual(fixtureFrames[index], frame.client.runs, `the fixture's ${frame.step} frame must equal the real reference app's`);
console.log(`The fixture's frames equal the real app's (${reference.frames.map(frame => frame.step).join(", ")}), so Edge shows the reference interaction.`);

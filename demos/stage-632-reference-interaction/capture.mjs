// Stage 632 (#329, lane C3b): re-records the Stage 72 reference app's interaction frames on Windows x86.
//   node demos/stage-632-reference-interaction/capture.mjs
// Stage 631's frame-capture.mjs runs the unchanged app on a private desktop that is never shown, with the
// hook's interaction script (Stage 401's posted inputs): the first frame, after typing "Ada" and after
// clicking Apply. Three runs must agree before recorded/reference-interaction.win-x86.json is written. The
// x64 app is recorded too, and its frames (pixels and window tree) must equal the win-x86 ones, which Stage
// 631's first frame then shares: one recording serves both architectures.
import assert from "node:assert/strict";
import { writeFileSync } from "node:fs";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { captureReferenceFrames } from "../stage-631-reference-form-frame/frame-capture.mjs";

const { recording, frames } = captureReferenceFrames({ script: "interaction" });
const x64 = captureReferenceFrames({ script: "interaction", architecture: "win-x64" });
assert.deepEqual(x64.frames, frames, "the x64 app's frames differ from the win-x86 app's");
recording.x64 = "identical frames (pixels and window tree)";
writeFileSync(join(root, "demos/stage-632-reference-interaction/recorded/reference-interaction.win-x86.json"),
    JSON.stringify({ recording, frames }) + "\n");
console.log("Wrote recorded/reference-interaction.win-x86.json");

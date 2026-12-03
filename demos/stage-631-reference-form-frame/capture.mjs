// Stage 631 (#329, lane C3b): re-records the Stage 72 reference app's first frame on Windows x86.
//   node demos/stage-631-reference-form-frame/capture.mjs
// frame-capture.mjs runs the unchanged app on a private desktop that is never shown; three runs must
// agree before recorded/reference-frame.win-x86.json is written. verify.mjs only reads the recording.
import { writeFileSync } from "node:fs";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { captureReferenceFrames } from "./frame-capture.mjs";

const { recording, frames: [first] } = captureReferenceFrames({});
writeFileSync(join(root, "demos/stage-631-reference-form-frame/recorded/reference-frame.win-x86.json"),
    JSON.stringify({ recording, tree: first.tree, client: first.client }) + "\n");
console.log("Wrote recorded/reference-frame.win-x86.json");

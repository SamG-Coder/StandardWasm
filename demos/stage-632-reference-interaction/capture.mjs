// Stage 632 (#329, lane C3b): re-records the Stage 72 reference app's interaction frames on Windows x86.
//   node demos/stage-632-reference-interaction/capture.mjs
// Stage 631's frame-capture.mjs runs the unchanged app on a private desktop that is never shown, with the
// hook's interaction script (Stage 401's posted inputs): the first frame, after typing "Ada" and after
// clicking Apply. Three runs must agree before recorded/reference-interaction.win-x86.json is written.
import { writeFileSync } from "node:fs";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { captureReferenceFrames } from "../stage-631-reference-form-frame/frame-capture.mjs";

const { recording, frames } = captureReferenceFrames({ script: "interaction" });
writeFileSync(join(root, "demos/stage-632-reference-interaction/recorded/reference-interaction.win-x86.json"),
    JSON.stringify({ recording, frames }) + "\n");
console.log("Wrote recorded/reference-interaction.win-x86.json");

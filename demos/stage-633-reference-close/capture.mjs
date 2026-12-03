// Stage 633 (#329, lane C3b): re-records the Stage 72 reference app's close on Windows x86.
//   node demos/stage-633-reference-close/capture.mjs
// Stage 631's frame-capture.mjs runs the unchanged app on a private desktop that is never shown, with the
// hook's close script: Stage 401's three steps (type "Ada", click Apply, WM_CLOSE). It records the frames,
// every message the form's six windows receive from WM_CLOSE on, which windows remain when the process
// exits, and its exit code. Three runs must agree before recorded/reference-close.win-x86.json is written.
import { writeFileSync } from "node:fs";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { captureReferenceFrames } from "../stage-631-reference-form-frame/frame-capture.mjs";

const { recording, frames, close, alive, exitCode } = captureReferenceFrames({ script: "close" });
writeFileSync(join(root, "demos/stage-633-reference-close/recorded/reference-close.win-x86.json"),
    JSON.stringify({ recording, frames, close, alive, exitCode }) + "\n");
console.log("Wrote recorded/reference-close.win-x86.json");

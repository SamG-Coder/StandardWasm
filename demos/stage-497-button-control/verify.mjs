import { join } from "node:path";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { root } from "../../scripts/toolchain.mjs";
import { recordedOracle } from "../stage-370-thread-message-pump/recorded-oracle.mjs";

// Stage 497 (lane D2 of #329, decision 0156): BUTTON and STATIC system classes. Work in progress:
// records the Windows x86 oracle (STANDARDWASM_RECORD_ORACLE=1) from hidden controls.
const stage = join(root, "demos/stage-497-button-control");
const { oracle } = recordedOracle(stage, "Controls", wasm32Runtime(), [join(stage, "operations.json")]);
console.log("Stage 497 oracle: " + oracle.operations.length + " operations recorded on " + oracle.os + ".");

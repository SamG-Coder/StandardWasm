import { runControlStage } from "../stage-497-button-control/controls-stage.mjs";

// Stage 498 (lane D2 of #329, decision 0170): native painting of themed push buttons (comctl32 v6:
// parent background, WM_CTLCOLORBTN, NM_CUSTOMDRAW, the Button theme parts and text) and text statics,
// printed into memory DCs and compared pixel by pixel with hidden Windows controls.
await runControlStage("stage-498-button-painting", "Themed push-button and STATIC painting");

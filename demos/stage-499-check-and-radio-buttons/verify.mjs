import { runControlStage } from "../stage-497-button-control/controls-stage.mjs";

// Stage 499 (lane D2 of #329, decision 0170): comctl32 v6 check boxes, three-state boxes, radio buttons
// (manual and automatic, with WS_GROUP groups) and group boxes: check state, clicks, keyboard,
// notifications and themed painting, against hidden Windows controls (recorded in oracle.json).
await runControlStage("stage-499-check-and-radio-buttons", "Check boxes, radio buttons and group boxes");

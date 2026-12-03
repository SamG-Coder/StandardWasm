import { runControlStage } from "./controls-stage.mjs";

// Stage 497 (lane D2 of #329, decision 0170): BUTTON behaviour as WinForms drives it (push, default and
// owner-draw buttons: clicks, keyboard, focus notifications, hot tracking, WM_DRAWITEM, styles, text and
// font) and the STATIC class's messages, against hidden Windows controls.
await runControlStage("stage-497-button-control", "BUTTON and STATIC behaviour");

import { runControlStage } from "../stage-497-button-control/controls-stage.mjs";

// Stage 521 (lane C3 of #329, decision 0167): the EDIT system class as WinForms' TextBox creates and
// drives it. The Windows x86 CLR ran the fixture's exports against comctl32 v6: hidden edits under a
// hidden form, and a shown TextBox on a private desktop. Edge replays them through the Stage 74 host
// and compares every result, message (the parent's and, subclassed, the edit's own) and pixel.
await runControlStage("stage-521-edit-control", "The EDIT class", { fixtureName: "EditControl" });

import { runControlStage } from "../stage-497-button-control/controls-stage.mjs";

// Stage 630 (#329, decision 0209): GDI text drawn straight onto a shown window. The Windows x86 CLR drew
// each string on a popup shown on a private desktop and read the client area back with BitBlt; Edge
// replays the same calls through the Stage 74 host and compares every pixel, alpha included.
await runControlStage("stage-630-window-text", "GDI text on a window surface", { fixtureName: "WindowText" });

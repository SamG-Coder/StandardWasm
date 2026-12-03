import { runControlStage } from "../stage-497-button-control/controls-stage.mjs";

// Stage 520 (lane C3 of #329): child windows painting inside shown top-level windows. The Windows x86
// CLR ran the fixture's exports on a private desktop: forms with BUTTON, STATIC and guest children,
// shown, invalidated, hidden, created and destroyed while shown. Edge replays them through the
// Stage 74 host and compares every message, update rectangle and captured pixel.
await runControlStage("stage-520-child-painting", "Child-window painting and clipping", { fixtureName: "ChildPainting" });

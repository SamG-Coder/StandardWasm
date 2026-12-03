import { runControlStage } from "../stage-497-button-control/controls-stage.mjs";

// Stage 522 (lane C3 of #329): GetDlgItem, UpdateWindow, WindowFromPoint and SetClassLongW, the user32
// entries WinForms reaches on a click and on closing (Stage 401's trace). The Windows x86 CLR ran the
// fixture's exports with shown windows on a private desktop; Edge replays them through the Stage 74 host.
await runControlStage("stage-522-window-queries", "Window queries", { fixtureName: "WindowQueries", desktop: true });

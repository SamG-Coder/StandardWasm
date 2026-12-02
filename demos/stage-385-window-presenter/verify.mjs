import { run } from "../../scripts/toolchain.mjs";

// Stage 385 (lane D of #329, decision 0128): part 1 checks the presenter's worker and page
// sides against a fake adapter; part 2 presents C#-painted windows through resource-host and
// lane C3's adapter. Both compare Edge screenshots with the surfaces bit for bit at 100% and 150%.
run(process.execPath, ["demos/stage-385-window-presenter/verify-presenter.mjs"]);
run(process.execPath, ["demos/stage-385-window-presenter/verify-windows.mjs"]);

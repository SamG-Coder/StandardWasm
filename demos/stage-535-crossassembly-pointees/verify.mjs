import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";

// Stage 535 (lane E of #329): P/Invokes taking pointers to value types from another assembly (Guid through the netstandard
// facade, Rect and Counter from CrossAssemblyTypes), as WinForms' RECT*, HANDLE* and GpGraphics* parameters do. The same
// Cases.cs runs on the x86 CLR against the real DLLs and in Edge; every case must match.
const stage = join(root, "demos", "stage-535-crossassembly-pointees");
const prepared = prepareOracle(stage, "Fixture", "CrossAssemblyPointeesFixture", "crossassembly-pointees");
await verifyInEdge(prepared, ["ole32", "user32", "kernel32"], "cross-assembly pointee results", { production: true });

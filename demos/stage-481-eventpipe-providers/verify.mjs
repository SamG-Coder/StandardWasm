import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";

// Stage 481 (lane E of #329, decision 0140): EventPipe providers, event definitions, writes and activity IDs
// through CoreCLR's EventPipeInternal QCalls with no trace session attached. The same Cases.cs runs on the
// Windows x86 CLR (CoreLib's own EventPipe) and in Edge (eventpipe-host.mjs); every case must match.
const stage = join(root, "demos", "stage-481-eventpipe-providers");
const prepared = prepareOracle(stage, "Fixture", "EventPipeFixture", "eventpipe-providers");
console.log("Oracle cases: " + prepared.oracle.cases.map(c => c.name + "=" + c.expected).join(", "));
await verifyInEdge(prepared, ["qcall", "advapi32"], "EventPipe provider and activity results");

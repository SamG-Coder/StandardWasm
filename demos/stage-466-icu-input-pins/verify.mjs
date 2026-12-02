import { existsSync } from "node:fs";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";

// Stage 466 (#273, decision 0112), on Stage 413's harness: spans pinned with &MemoryMarshal.GetReference and
// passed directly to System.Globalization.Native's const UChar* inputs. The same Cases.cs runs on the Windows
// x86 CLR (CoreLib's Interop.Globalization, Windows' ICU) and in Edge (the fixture's DllImports, answered by
// globalization-host.mjs over the ICU sidecar).
const sidecar = process.env.STANDARDWASM_ICU_SIDECAR || join(root, "artifacts", "icu-sidecar.wasm");
const data = process.env.STANDARDWASM_ICU_DATA || join(process.env.USERPROFILE, ".nuget", "packages",
    "microsoft.netcore.app.runtime.mono.browser-wasm", wasm32Runtime().version, "runtimes", "browser-wasm", "native", "icudt.dat");
if (!existsSync(sidecar)) throw Error("Build the ICU sidecar first (Stage 336's build-icu.ps1) or set STANDARDWASM_ICU_SIDECAR.");
if (!existsSync(data)) throw Error("The browser-wasm ICU data was not found; set STANDARDWASM_ICU_DATA.");
const stage = join(root, "demos", "stage-466-icu-input-pins");
const prepared = prepareOracle(stage, "Fixture", "IcuInputPins", "icu-input-pins", "net10.0");
console.log("Windows ICU " + prepared.oracle.icuVersion + "; browser data " + data + ".");
// A located profile difference: NlsShape compiles CompareInfo.NlsCompareString's pin shape into
// kernel32!CompareStringEx (decision 0112). Windows answers it; the browser host leaves the NLS entry
// unregistered, so Edge must report exactly the caught EntryPointNotFoundException and still differ.
const differences = {
    NlsShape: { edge: "899", issue: 273, reason: "kernel32!CompareStringEx is not registered in the browser host (the NLS path)" },
};
await verifyInEdge(prepared, ["system.globalization.native", "kernel32"], "ICU input pin results", { icu: { sidecar, data }, differences });

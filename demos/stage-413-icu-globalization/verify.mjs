import { existsSync } from "node:fs";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { wasm32Runtime } from "../../scripts/runtime-packs.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";

// Stage 413 (#206, lane E of #329, decision 0123): en-US culture data, collation, casing, normalization
// and IDNA through CoreCLR's System.Globalization.Native entries. The same Cases.cs runs on the Windows
// x86 CLR (CoreLib's internal Interop.Globalization, Windows' ICU) and in Edge (the fixture's DllImports,
// answered by globalization-host.mjs over lane B's ICU sidecar with the browser-wasm pack's icudt.dat).
const sidecar = process.env.STANDARDWASM_ICU_SIDECAR || join(root, "artifacts", "icu-sidecar.wasm");
const data = process.env.STANDARDWASM_ICU_DATA || join(process.env.USERPROFILE, ".nuget", "packages",
    "microsoft.netcore.app.runtime.mono.browser-wasm", wasm32Runtime().version, "runtimes", "browser-wasm", "native", "icudt.dat");
if (!existsSync(sidecar)) throw Error("Build the ICU sidecar first (Stage 336's build-icu.ps1) or set STANDARDWASM_ICU_SIDECAR.");
if (!existsSync(data)) throw Error("The browser-wasm ICU data was not found; set STANDARDWASM_ICU_DATA.");
const stage = join(root, "demos", "stage-413-icu-globalization");
const prepared = prepareOracle(stage, "Fixture", "IcuGlobalizationFixture", "icu-globalization");
console.log("Windows ICU " + prepared.oracle.icuVersion + "; browser data " + data + ".");
// Located profile differences (#391): the browser-wasm icudt.dat ships without the lang/region display-name
// tables, so ICU 68.2 falls back to codes ("en (US)", "en", "US") where Windows ICU gives "English (United
// States)", "English", "United States". The runner requires exactly these recorded Edge values and requires
// them to still differ from Windows; every other case must match Windows exactly.
const reason = "browser-wasm icudt.dat has no display-name tables; ICU falls back to codes";
const differences = {
    DisplayNames: { edge: "645645", issue: 391, reason },
    LanguageNames: { edge: "270270", issue: 391, reason },
    CountryNames: { edge: "317899", issue: 391, reason },
};
await verifyInEdge(prepared, ["system.globalization.native"], "ICU globalization results", { icu: { sidecar, data }, differences });

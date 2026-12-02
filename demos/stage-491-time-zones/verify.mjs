import assert from "node:assert/strict";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";
import { windowsTimeZoneKey } from "../stage-74-executable-entry/time-zone-host.mjs";

// Stage 491 (lane E of #329, decision 0155): the launch time zone from Windows' recorded time zone data, for a fixed list of
// zones. The oracle names each Windows key on the x86 CLR (never the machine's own zone). Edge runs each zone's cases with the
// page and the launch pinned to the IANA id below, which time-zones.json must map to the same key.
const zones = ["UTC", "America/Los_Angeles", "Europe/London", "Australia/Sydney", "Asia/Calcutta", "Australia/Lord_Howe"];
const prepared = prepareOracle(join(root, "demos", "stage-491-time-zones"), "Fixture", "TimeZonesFixture", "time-zones");
assert.equal(prepared.oracle.zones.length, zones.length);
for (const [index, ianaZone] of zones.entries()) {
    const key = prepared.oracle.zones[index];
    assert.equal(windowsTimeZoneKey(ianaZone), key, "time-zones.json maps " + ianaZone + " to " + key);
    console.log("Zone " + index + ": " + key + " (" + ianaZone + ")");
    const cases = prepared.oracle.cases.filter(test => test.name.startsWith("Zone" + index + "_"));
    await verifyInEdge({ ...prepared, oracle: { ...prepared.oracle, cases } }, ["kernel32"], key + " results", { timeZone: ianaZone });
}

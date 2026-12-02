import assert from "node:assert/strict";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";
import { windowsTimeZoneKey } from "../stage-74-executable-entry/time-zone-host.mjs";

// Stage 491 (lane E of #329, decision 0155): the launch time zone from Windows' recorded time zone data. The oracle runs
// on the x86 CLR in the machine's zone and records its Windows key and IANA id; Edge runs pinned to that IANA zone (page
// time zone and platform.timeZone), and the launch answers from the key time-zones.json maps it to.
const prepared = prepareOracle(join(root, "demos", "stage-491-time-zones"), "Fixture", "TimeZonesFixture", "time-zones");
const { windowsZone, ianaZone } = prepared.oracle;
assert.equal(windowsTimeZoneKey(ianaZone), windowsZone, "time-zones.json maps " + ianaZone + " to the oracle's key");
console.log("Oracle zone " + windowsZone + " (" + ianaZone + ").");
await verifyInEdge(prepared, ["kernel32"], "time zone results", { timeZone: ianaZone });

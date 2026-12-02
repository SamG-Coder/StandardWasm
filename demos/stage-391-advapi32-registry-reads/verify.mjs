import assert from "node:assert/strict";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { browserRegistrySnapshot, createAdvapiRegistry } from "../stage-74-executable-entry/advapi-host.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";

// Stage 391 (issues #274 and #329, lane E, decision 0114): ADVAPI32 registry reads against the
// read-only browser registry snapshot, compared with the real registry through the x86 CLR in
// Edge. Write access is diagnosed, never pretended, which is checked first without compiling.
{
    const memory = new WebAssembly.Memory({ initial: 1 });
    const state = { system: 0, pinvoke: 0, memory };
    const registry = createAdvapiRegistry();
    // KEY_SET_VALUE on HKCU.
    assert.throws(() => registry["advapi32!RegOpenKeyExW"](state, 0x80000001 | 0, 0, 0, 0x2, 64), /write access/);
    assert.throws(() => registry["advapi32!RegOpenKeyExW"](state, 0x80000001 | 0, 0, 0, 0x20019, 0), /access violation/);
    // The snapshot holds exactly the keys the WinForms startup reads: the theme key, and (decision 0155) Windows' recorded
    // time zones, each with its Dynamic DST subkey where Windows has one.
    const timeZones = String.raw`HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Time Zones\ `.trim();
    const keys = Object.keys(browserRegistrySnapshot);
    assert.equal(keys[0], "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize");
    assert.ok(keys.slice(1).every(key => key.startsWith(timeZones)), "only time zone keys follow the theme key");
    assert.ok(keys.includes(timeZones + "UTC"));
}

const stage = join(root, "demos", "stage-391-advapi32-registry-reads");
await verifyInEdge(prepareOracle(stage, "Fixture", "RegistryReadsFixture", "advapi32-registry-reads"),
    ["advapi32"], "ADVAPI32 registry-read results");

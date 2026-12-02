import assert from "node:assert/strict";
import { join } from "node:path";
import { root } from "../../scripts/toolchain.mjs";
import { prepareOracle, verifyInEdge } from "../stage-390-kernel32-process-services/platform-cases.mjs";
import { registryTypes } from "../stage-74-executable-entry/advapi-host.mjs";

// Stage 426 (lane E of #329, decision 0153): advapi32 RegEnumKeyExW, RegEnumValueW and RegQueryInfoKeyW. The Windows x86
// CLR runs Cases.cs against a private application hive (RegLoadAppKeyW) holding a fixed tree, and records the tree.
// Edge runs the same cases against a launch registry snapshot built from that tree, under
// HKEY_CURRENT_USER\Software\StandardWasm\Stage426. Every case must match.
const stage = join(root, "demos", "stage-426-registry-enumeration");
const prepared = prepareOracle(stage, "Fixture", "RegistryEnumerationFixture", "registry-enumeration");
const { subKeys, values } = prepared.oracle.tree;
const base = "HKEY_CURRENT_USER\\Software\\StandardWasm\\Stage426";
const snapshot = { [base]: Object.fromEntries(values.map(({ name, type, value }) =>
    [name, { type, value: type === registryTypes.dword ? Number(value) : value }])) };
// Subkeys in the order Windows created them; the host sorts them as a hive does.
for (const name of subKeys) snapshot[base + "\\" + name] = {};
assert.deepEqual(Object.keys(snapshot[base]), ["Zeta", "Alpha", "mid"]);
await verifyInEdge(prepared, ["advapi32"], "registry enumeration results", { registry: snapshot });

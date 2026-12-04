import { readFileSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

// BranchIl record kinds are plain integer constants, so two PRs that each take the next free number
// (it happened twice with 480) merge cleanly and silently alias two records: StackDepths and
// BranchWasm then treat one record as the other. This check fails when two BranchIl constants share
// a value, except the operand flags and the record width listed below, which are not record kinds.
// Run it with `node scripts/record-kinds.mjs`; npm test runs it first.
const operandConstants = new Set([
    "Width",               // the record width, not a kind
    "BoundObjectElement",  // an operand flag of LoadInlineStorage
    "ProvenNativeZero",    // an operand-3 flag of conversions
    "MethodSpecCallvirt",  // an operand flag of MethodSpec calls
    "CheckedStringCharacters", // an operand flag of TakeFreshCharacterLocation (#502)
]);

export function checkRecordKinds(source) {
    const kinds = new Map();
    const duplicates = [];
    for (const declaration of source.matchAll(/internal const int ([^;]+);/g)) {
        for (const part of declaration[1].split(",")) {
            const match = /^\s*(\w+)\s*=\s*(-?\d+)\s*$/.exec(part);
            if (!match || operandConstants.has(match[1])) continue;
            const value = Number(match[2]);
            if (kinds.has(value)) duplicates.push(`${match[1]} and ${kinds.get(value)} are both ${value}`);
            else kinds.set(value, match[1]);
        }
    }
    if (duplicates.length) throw Error("BranchIl record kinds collide: " + duplicates.join("; ") +
        ". Give the newer one the next free number (or list a non-kind operand constant in scripts/record-kinds.mjs).");
    return kinds.size;
}

const branchIl = join(fileURLToPath(new URL("..", import.meta.url)), "src", "PortableCompiler", "BranchIl.cs");
export const recordKindCount = () => checkRecordKinds(readFileSync(branchIl, "utf8"));

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1])
    console.log(`BranchIl: ${recordKindCount()} distinct record kinds.`);

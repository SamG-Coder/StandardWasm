import { readdirSync, readFileSync, statSync } from "node:fs";
import { join, relative } from "node:path";
import { root } from "./toolchain.mjs";

// Measures copied code in the demos (owner concern, #329): how many demo files share at least one block of
// WINDOW consecutive non-trivial lines with another demo file. Lines are trimmed; blank lines, lone braces and
// comments are ignored, so formatting differences do not hide a copy. Build outputs are skipped.
//
//   node scripts/duplicate-blocks.mjs            counts for .mjs and .cs under demos/
//   node scripts/duplicate-blocks.mjs --top 20   also the most widely copied blocks
const WINDOW = 6;
const top = process.argv.includes("--top") ? Number(process.argv[process.argv.indexOf("--top") + 1]) : 0;
const demos = join(root, "demos");

function files(directory, extension, found = []) {
    for (const entry of readdirSync(directory, { withFileTypes: true })) {
        if (entry.name === "bin" || entry.name === "obj" || entry.name === "node_modules") continue;
        const path = join(directory, entry.name);
        if (entry.isDirectory()) files(path, extension, found);
        else if (entry.name.endsWith(extension) && statSync(path).size > 0) found.push(path);
    }
    return found;
}

function lines(path) {
    return readFileSync(path, "utf8").split(/\r?\n/u).map(line => line.trim())
        .filter(line => line.length > 1 && !line.startsWith("//") && !line.startsWith("*") && !line.startsWith("/*"));
}

function measure(extension) {
    const paths = files(demos, extension);
    const owners = new Map(); // block -> set of files
    for (const path of paths) {
        const text = lines(path);
        const seen = new Set();
        for (let i = 0; i + WINDOW <= text.length; i++) {
            const block = text.slice(i, i + WINDOW).join("\n");
            if (seen.has(block)) continue;
            seen.add(block);
            if (!owners.has(block)) owners.set(block, new Set());
            owners.get(block).add(path);
        }
    }
    const shared = new Set();
    for (const set of owners.values()) if (set.size > 1) for (const path of set) shared.add(path);
    const widest = [...owners.entries()].filter(([, set]) => set.size > 1).sort((a, b) => b[1].size - a[1].size);
    return { extension, files: paths.length, sharing: shared.size, widest };
}

for (const extension of [".mjs", ".cs"]) {
    const result = measure(extension);
    console.log(`${extension}: ${result.sharing} of ${result.files} demo files share a ${WINDOW}-line block with another file.`);
    for (const [block, set] of result.widest.slice(0, top)) {
        const sample = relative(root, [...set][0]);
        console.log(`  ${set.size} files, e.g. ${sample}: ${block.split("\n")[0].slice(0, 100)}`);
    }
}

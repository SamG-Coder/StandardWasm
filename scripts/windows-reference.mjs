import { createHash } from "node:crypto";
import { existsSync, readdirSync, readFileSync, statSync, writeFileSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { release, version } from "node:os";
import { join, relative } from "node:path";
import { root } from "./toolchain.mjs";

// Owner direction (#329, 2026-12-02): routine runs open no WinForms or Win32 UI on the desktop.
// A stage that compares the browser with real Windows keeps the Windows result as a checked-in
// recording. --capture-windows is the only path that launches the desktop program, and it rewrites
// the recording. Each recording carries a hash of the C# sources and projects that produced it. A
// changed desktop program then fails as stale instead of comparing new code against old Windows
// results (the same rule as Stages 370-374).
export const captureWindows = process.argv.includes("--capture-windows");

// Some recordings hold only the values the desktop program itself asserts (it fails on Windows
// otherwise), because no Windows run was ever recorded and the owner chose not to capture one.
// Browser checks without a Windows counterpart are labelled with this note and are never reported
// as compared with Windows.
export const unrecordedNote = "no Windows reference recorded; owner direction 2026-12-02";

// Paths are files or directories, relative to the repository root. Directories contribute every
// .cs and .csproj file below them, excluding build output.
export function windowsSourceHash(paths) {
    const files = paths.flatMap(path => sourceFiles(join(root, path)));
    const hash = createHash("sha256");
    for (const file of [...new Set(files)].sort())
        hash.update(relative(root, file).replaceAll("\\", "/")).update("\0")
            .update(readFileSync(file, "utf8").replace(/\r\n/g, "\n")).update("\0");
    return hash.digest("hex");
}

function sourceFiles(path) {
    if (!statSync(path).isDirectory()) return [path];
    return readdirSync(path, { withFileTypes: true }).flatMap(entry => {
        if (entry.isDirectory()) return entry.name === "bin" || entry.name === "obj" ? [] : sourceFiles(join(path, entry.name));
        return /\.(cs|csproj)$/.test(entry.name) ? [join(path, entry.name)] : [];
    });
}

// Describes the machine a capture ran on, for the recording's provenance.
export function windowsMachine(runs) {
    const sdk = spawnSync("dotnet", ["--version"], { encoding: "utf8" }).stdout.trim();
    const desktop = spawnSync("dotnet", ["--list-runtimes"], { encoding: "utf8" }).stdout.split(/\r?\n/)
        .filter(line => line.startsWith("Microsoft.WindowsDesktop.App ")).map(line => line.split(" ")[1]).at(-1);
    return { recorded: new Date().toISOString().slice(0, 10), windows: release() + " " + version(), sdk, desktop, runs };
}

// Returns the recorded Windows result at `file` (relative to the repository root). With
// --capture-windows, `capture()` first runs the desktop program and returns the result, which is
// written with the source hash. Without it the recording must exist and be current.
export function windowsReference(file, sources, capture) {
    const path = join(root, file);
    const hash = windowsSourceHash(sources);
    if (captureWindows) {
        const captured = capture();
        writeFileSync(path, JSON.stringify({ sources: hash, ...captured }, null, 1) + "\n");
    }
    if (!existsSync(path))
        throw Error(`No recorded Windows result at ${file}. Record it on Windows with --capture-windows ` +
            "(this launches the real desktop program).");
    const reference = JSON.parse(readFileSync(path, "utf8"));
    if (reference.sources !== hash)
        throw Error(`The desktop program changed since ${file} was recorded. Re-record it on Windows with ` +
            "--capture-windows (this launches the real desktop program).");
    return reference;
}

// Aggregates every distinct compile-blocking site in a Stage 117 census (lane E of #329, for the coordinator's distance report).
// For each reached method with a -2 or -1 verdict, the census records where its compile stops first: a site in its own body or
// in a callee's (its closure). This groups those sites, counts the methods each blocks, and assigns a likely owning lane.
// Three kinds are kept apart:
// - located sites: a method and IL offset;
// - method-level verdicts (IL -1): the compiler rejected the method as a whole; grouped by the census's suspected cause;
// - unjudged: the census could not compile the method as a standalone export (export ABI, no IL body) so it has no verdict
//   about the body; these are a measurement limit, not blockers.
// Usage, after demos/stage-117-winforms-census/run.mjs:
//   CENSUS_SHA=<main sha> node demos/stage-117-winforms-census/blocking-sites.mjs artifacts/winforms-census/census.json demos/stage-117-winforms-census/recorded/blocking-sites
import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
const [censusPath, outDir] = process.argv.slice(2);
const census = JSON.parse(readFileSync(censusPath, "utf8"));
const byId = new Map(census.methods.map(m => [m.assembly + "#" + m.methodDef, m]));

// Likely owner from the site's category and detail (lanes as the coordinator named them).
function owner(status, category, detail) {
    const text = category + " " + detail;
    if (status === -1) return "G";
    // The census found no distinguishing feature: the cause is unknown until the method is compiled on its own.
    if (/no distinguishing signature or local type/.test(text)) return "?";
    if (/P\/Invoke|VARIANT|calli|ComWrappers|ComWeakRef|Windows\.Win32\.System\.Com|Windows\.Win32\.System\.Variant|\.I[A-Z][A-Za-z]+::|IUnknown|ObjectHandleOnStack/.test(text)) return "C2";
    if (/virtual dispatch|interface dispatch|delegate|ldftn|ldvirtftn|constrained|callvirt/i.test(text)) return "C";
    if (/managed byref|pinned local|ldloca|ldflda|ldarga|ldelema|stackalloc|Span|pin|ldobj|stobj|ldtoken|RuntimeType|TypeHandle|generic method instantiation|generic value-type|member of generic type|reflection|explicit-layout|value-type field|value-type newobj|value-type instance call|stloc|ldloc|opcode:/i.test(text)) return "B";
    return "A";
}

const located = new Map(), methodLevel = new Map();
let unjudged = 0, blocked = 0;
const statuses = { "-2": 0, "-1": 0 };
for (const method of census.methods) {
    const verdict = method.compiler;
    if (!verdict || (verdict.status !== -2 && verdict.status !== -1)) continue;
    blocked++;
    statuses[verdict.status]++;
    const category = verdict.category ?? "", detail = verdict.detail ?? "";
    if (/^export ABI|^no IL body/.test(category)) { unjudged++; continue; }
    const match = /^\[([^,]+), MethodDef (\d+), IL (.+)\]$/.exec(verdict.site);
    const il = match ? match[3] : "?";
    if (il === "-1") {
        const key = verdict.status + "|" + category + "|" + detail;
        const group = methodLevel.get(key) ?? { status: verdict.status, category, detail, count: 0, examples: [] };
        group.count++;
        if (group.examples.length < 2) group.examples.push(method.name);
        group.owner = owner(verdict.status, category, detail);
        methodLevel.set(key, group);
        continue;
    }
    let site = located.get(verdict.site);
    if (!site) {
        const target = match ? byId.get(match[1] + "#" + match[2]) : undefined;
        site = { method: target?.name ?? verdict.site, il, status: verdict.status, category, detail, count: 0 };
        site.owner = owner(site.status, category, detail);
        located.set(verdict.site, site);
    }
    site.count++;
}
const sites = [...located.values()].sort((a, b) => b.count - a.count || a.method.localeCompare(b.method));
const groups = [...methodLevel.values()].sort((a, b) => b.count - a.count);
const owners = ["A", "B", "C", "C2", "G", "?"];
const sum = list => list.reduce((n, s) => n + s.count, 0);
const cell = text => String(text).replace(/\|/g, "\\|").replace(/`/g, "'").replace(/\s+/g, " ");
const short = name => name.length > 90 ? name.slice(0, 87) + "..." : name;

const summary = [
    `**Census of main \`${process.env.CENSUS_SHA ?? "?"}\`.** Whole-program stop: \`${census.compiler.entry.site}\` (${census.compiler.entry.category}). ` +
    `${census.graph.reachedMethods} methods are reached from \`Program.Main\` (Application.Run, the form, Button and TextBox paths included).`,
    "",
    `- **${blocked} reached methods don't compile** (-2: ${statuses["-2"]}, -1: ${statuses["-1"]}). Each is counted once, at the first site its compile stops (its own body or a callee's).`,
    `- **${sites.length} distinct located blocking sites** (a method and IL offset) block **${sum(sites)}** of them.`,
    `- **${groups.length} method-level causes** (the compiler rejects the method as a whole, IL -1) block **${sum(groups)}**.`,
    `- **${unjudged} are unjudged:** the census can't compile them as a standalone export (signature), so it has no verdict on their bodies. They are a measurement limit, not blockers.`,
    "",
    "| Likely owner | Located sites | Methods they block | Method-level causes | Methods they block |",
    "| --- | ---: | ---: | ---: | ---: |",
    ...owners.map(o => {
        const s = sites.filter(x => x.owner === o), g = groups.filter(x => x.owner === o);
        return `| ${o} | ${s.length} | ${sum(s)} | ${g.length} | ${sum(g)} |`;
    }),
    `| **Total** | **${sites.length}** | **${sum(sites)}** | **${groups.length}** | **${sum(groups)}** |`,
].join("\n");
writeFileSync(join(outDir, "summary.md"), summary + "\n");

const siteRow = (s, i) => `| ${i + 1} | ${s.count} | ${s.owner} | ${s.status} | ${cell(short(s.method))} | ${s.il} | ${cell(s.category)}${s.detail ? ": " + cell(short(s.detail)) : ""} |`;
const siteHeader = "| # | Blocks | Owner | Status | Method | IL | Category |\n| ---: | ---: | --- | ---: | --- | --- | --- |";
writeFileSync(join(outDir, "located.md"), siteHeader + "\n" + sites.map(siteRow).join("\n") + "\n");
const groupRow = (g, i) => `| ${i + 1} | ${g.count} | ${g.owner} | ${g.status} | ${cell(g.category)}${g.detail ? ": " + cell(short(g.detail)) : ""} | ${cell(g.examples.map(short).join("; "))} |`;
writeFileSync(join(outDir, "method-level.md"), "| # | Methods | Owner | Status | Cause | Examples |\n| ---: | ---: | --- | ---: | --- | --- |\n" +
    groups.map(groupRow).join("\n") + "\n");
writeFileSync(join(outDir, "located.tsv"), "rank\tblocks\towner\tstatus\tmethod\til\tcategory\tdetail\n" +
    sites.map((s, i) => [i + 1, s.count, s.owner, s.status, s.method, s.il, s.category, s.detail].join("\t")).join("\n") + "\n");
console.log(summary);
console.log("sizes: located.md " + readFileSync(join(outDir, "located.md")).length + ", method-level.md " + readFileSync(join(outDir, "method-level.md")).length);

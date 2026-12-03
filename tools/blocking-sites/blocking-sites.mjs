// Every distinct compile-blocking site in the WinForms reference app's reach (lane E of #329). Node only; it reads a Stage 117
// census and, optionally, lane F's Stage 401 traces, and opens no window.
//
// For each reached method with a -2 or -1 verdict, the census records where its compile stops first: a site in its own body
// or in a callee's. This groups those sites, counts the methods each blocks, and gives each a likely owning lane. Three kinds
// are kept apart:
// - located sites: a method and IL offset;
// - method-level verdicts (IL -1): the compiler rejects the method as a whole; grouped by the census's suspected cause;
// - unjudged: the census could not compile the method as a standalone export (export ABI, no IL body, an open generic
//   definition that only its closed instantiations in callers can judge), so it has no verdict
//   on the body. These are a measurement limit, not blockers.
//
// With --trace (Stage 401's recorded startup and interaction traces), it also reports the blocked methods on executed
// paths: every P/Invoke stub whose DLL entry a trace shows the app binding, and the census's reach path from Program.Main to
// it (one path per method, the first the census found). QCalls bind inside the runtime and are not in the traces, so this
// covers the P/Invoke-reaching paths only: a lower bound on what the app executes.
//
// Usage, after node demos/stage-117-winforms-census/run.mjs:
//   node tools/blocking-sites/blocking-sites.mjs --census artifacts/winforms-census/census.json --sha <main sha>
//     --out docs/winforms-blocking-sites
//     --trace demos/stage-401-winforms-startup-imports/recorded/startup-imports.win-x86.json
//     --trace demos/stage-401-winforms-startup-imports/recorded/interaction.win-x86.json
//     --edges artifacts/winforms-census/edges.tsv   (optional: from tools/CallEdges)
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";

const options = { trace: [] };
for (let i = 2; i < process.argv.length; i += 2) {
    const name = process.argv[i].replace(/^--/u, "");
    if (name === "trace") options.trace.push(process.argv[i + 1]);
    else options[name] = process.argv[i + 1];
}
if (!options.census || !options.out) throw Error("Usage: blocking-sites.mjs --census <census.json> --out <dir> [--sha <sha>] [--trace <file>]... [--edges <file>]");
const census = JSON.parse(readFileSync(options.census, "utf8"));
const byId = new Map(census.methods.map(m => [m.id ?? m.assembly + "#" + m.methodDef, m]));
const idOf = m => m.id ?? m.assembly + "#" + m.methodDef;

// The likely owning lane from the site's category and detail (#329's lanes).
export function owner(status, category, detail) {
    const text = category + " " + detail;
    if (status === -1) return "G";
    if (/no distinguishing signature or local type/u.test(text)) return "?";
    if (/P\/Invoke|VARIANT|calli|ComWrappers|ComWeakRef|Windows\.Win32\.System\.Com|Windows\.Win32\.System\.Variant|\.I[A-Z][A-Za-z]+::|IUnknown|ObjectHandleOnStack/u.test(text)) return "C2";
    if (/virtual dispatch|interface dispatch|delegate|ldftn|ldvirtftn|constrained|callvirt/iu.test(text)) return "C";
    if (/managed byref|pinned local|ldloca|ldflda|ldarga|ldelema|stackalloc|Span|pin|ldobj|stobj|ldtoken|RuntimeType|TypeHandle|generic method instantiation|generic value-type|member of generic type|reflection|explicit-layout|value-type field|value-type newobj|value-type instance call|stloc|ldloc|opcode:/iu.test(text)) return "B";
    return "A";
}
const owners = ["A", "B", "C", "C2", "G", "?"];

// The swarm group (G1-G11, #329 comment 7364524594) a site or method-level cause belongs to. Groups overlap,
// so the rules run in a fixed order and the first match wins: -1 verdicts, then the unnamed method-level
// bucket, interop, span views, then the IL-level groups. Anything else is "other".
export function swarmGroup(status, category, detail) {
    const text = category + " " + detail;
    if (status === -1) return "G11";
    if (/no distinguishing signature or local type/u.test(text)) return "G8";
    if (/P\/Invoke|ObjectHandleOnStack|VARIANT|calli|ComWrappers|ComWeakRef|Windows\.Win32\.System\.Com|IUnknown|\.I[A-Z][A-Za-z]+::/u.test(text) ||
        /^method-level: value type: Windows\.Win32\./u.test(category + ": " + detail)) return "G9";
    if (/_firstChar|span view|reinterpret|writable char pin/iu.test(text)) return "G10";
    if (/^method-level: (managed byref|pinned local|Span<T>)/u.test(category)) return "G3";
    if (/^opcode: (ldloca|ldarga|stloc|ldloc|starg)/u.test(category)) return "G1";
    if (/value-type instance call|field ldflda/u.test(category)) return "G2";
    if (/virtual dispatch|interface dispatch|delegate|ldftn|ldvirtftn|constrained/iu.test(category)) return "G4";
    if (/generic method instantiation|linked target|member of generic type|generic method definition|generic (value|reference)-type instantiation/u.test(category)) return "G5";
    if (/static constructor|type initializer|exception filter|runtime internal call|static field/u.test(category)) return "G6";
    if (/castclass|isinst|value-type newobj|ldtoken|explicit-layout/u.test(category)) return "G7";
    return "other";
}
const swarmGroups = ["G1", "G2", "G3", "G4", "G5", "G6", "G7", "G8", "G9", "G10", "G11", "other"];
const swarmKey = "Groups follow #329 comment 7364524594. G1: address-taken locals and arguments. G2: value-type receiver " +
    "calls and field ldflda. G3: method-level managed byrefs and pinned locals. G4: dispatch, ldftn, constrained. G5: generics and " +
    "linked call targets. G6: type initializers, exception filters, runtime internal calls. G7: casts, value-type newobj, ldtoken, " +
    "explicit layout. G8: method-level with no distinguishing feature. G9: P/Invoke, COM, ObjectHandleOnStack, native structs. G10: " +
    "span views and char pins. G11: -1 sites. other: no group's rule matches (for example declaring reference types).";
const ownerKey = "Owners are likely, from each site's category. A: startup compiler (type initializers, linked calls, generic " +
    "definitions, declaring types). B: spans, managed byrefs, pins, field addresses and reflection. C: dispatch (virtual, " +
    "interface, constrained, delegates). C2: interop (P/Invoke targets, COM, ObjectHandleOnStack, calli). G: -1 sites. ?: " +
    "method-level with no feature the census can name.";

// Classifies the blocked methods of a set (all reached methods, or the executed-path subset).
function classify(methods) {
    const located = new Map(), methodLevel = new Map();
    const result = { blocked: 0, minusTwo: 0, minusOne: 0, unjudged: 0 };
    for (const method of methods) {
        const verdict = method.compiler;
        if (!verdict || (verdict.status !== -2 && verdict.status !== -1)) continue;
        result.blocked++;
        if (verdict.status === -2) result.minusTwo++; else result.minusOne++;
        // A verdict with no site (a compile that threw, recorded by the census as uncompiled) is kept as a
        // method-level cause of its own, so it is counted and visible rather than dropped.
        const category = verdict.category ?? (verdict.site ? "" : "no site: compile threw (counted as uncompiled)"),
            detail = verdict.detail ?? "";
        if (/^export ABI|^no IL body|^open generic definition/u.test(category)) { result.unjudged++; continue; }
        const match = verdict.site ? /^\[([^,]+), MethodDef (\d+), IL (.+)\]$/u.exec(verdict.site) : null;
        const il = match ? match[3] : verdict.site ? "?" : "-1";
        if (il === "-1") {
            const key = verdict.status + "|" + category + "|" + detail;
            const group = methodLevel.get(key) ?? { status: verdict.status, category, detail, count: 0, examples: [],
                owner: owner(verdict.status, category, detail), swarm: swarmGroup(verdict.status, category, detail) };
            group.count++;
            if (group.examples.length < 2) group.examples.push(method.name);
            methodLevel.set(key, group);
            continue;
        }
        let site = located.get(verdict.site);
        if (!site) {
            const target = match ? byId.get(match[1] + "#" + match[2]) : undefined;
            site = { method: target?.name ?? verdict.site, il, status: verdict.status, category, detail, count: 0,
                owner: owner(verdict.status, category, detail), swarm: swarmGroup(verdict.status, category, detail) };
            located.set(verdict.site, site);
        }
        site.count++;
    }
    result.sites = [...located.values()].sort((a, b) => b.count - a.count || a.method.localeCompare(b.method));
    result.groups = [...methodLevel.values()].sort((a, b) => b.count - a.count);
    return result;
}

const sum = list => list.reduce((n, s) => n + s.count, 0);
const cell = text => String(text).replace(/\|/gu, "\\|").replace(/`/gu, "'").replace(/\s+/gu, " ");
const short = name => name.length > 90 ? name.slice(0, 87) + "..." : name;
const ownerTable = result => [
    "| Likely owner | Located sites | Methods they block | Method-level causes | Methods they block |",
    "| --- | ---: | ---: | ---: | ---: |",
    ...owners.map(o => {
        const s = result.sites.filter(x => x.owner === o), g = result.groups.filter(x => x.owner === o);
        return `| ${o} | ${s.length} | ${sum(s)} | ${g.length} | ${sum(g)} |`;
    }),
    `| **Total** | **${result.sites.length}** | **${sum(result.sites)}** | **${result.groups.length}** | **${sum(result.groups)}** |`,
];
// Per swarm group: located sites and method-level causes, and the methods each blocks (each method once).
const groupTable = result => [
    "| Group | Located sites | Methods they block | Method-level causes | Methods they block | Methods blocked |",
    "| --- | ---: | ---: | ---: | ---: | ---: |",
    ...swarmGroups.map(g => {
        const s = result.sites.filter(x => x.swarm === g), c = result.groups.filter(x => x.swarm === g);
        return `| ${g} | ${s.length} | ${sum(s)} | ${c.length} | ${sum(c)} | **${sum(s) + sum(c)}** |`;
    }),
    `| **Total** | **${result.sites.length}** | **${sum(result.sites)}** | **${result.groups.length}** | **${sum(result.groups)}** | ` +
    `**${sum(result.sites) + sum(result.groups)}** |`,
];
const siteHeader = "| # | Blocks | Group | Owner | Status | Method | IL | Category |\n| ---: | ---: | --- | --- | ---: | --- | --- | --- |";
const siteRows = sites => sites.map((s, i) => `| ${i + 1} | ${s.count} | ${s.swarm} | ${s.owner} | ${s.status} | ${cell(short(s.method))} | ${s.il} | ` +
    `${cell(s.category)}${s.detail ? ": " + cell(short(s.detail)) : ""} |`);
const causeHeader = "| # | Methods | Group | Owner | Status | Cause | Examples |\n| ---: | ---: | --- | --- | ---: | --- | --- |";
const groupRows = groups => groups.map((g, i) => `| ${i + 1} | ${g.count} | ${g.swarm} | ${g.owner} | ${g.status} | ${cell(g.category)}` +
    `${g.detail ? ": " + cell(short(g.detail)) : ""} | ${cell(g.examples.map(short).join("; "))} |`);

mkdirSync(options.out, { recursive: true });
const all = classify(census.methods);
const summary = [
    `Census of main \`${options.sha ?? "?"}\`. Whole-program stop: \`${census.compiler.entry.site}\` (${census.compiler.entry.category}). ` +
    `${census.graph.reachedMethods} methods are reached from \`Program.Main\`.`,
    "",
    `- **${all.blocked} reached methods don't compile** (-2: ${all.minusTwo}, -1: ${all.minusOne}). Each counts once, at the first site its compile stops.`,
    `- **${all.sites.length} distinct located sites** block **${sum(all.sites)}** of them.`,
    `- **${all.groups.length} method-level causes** block **${sum(all.groups)}**.`,
    `- **${all.unjudged} are unjudged:** the census can't compile them as a standalone export, so it has no verdict on their bodies.`,
    "",
    "By swarm group:",
    "",
    ...groupTable(all),
    "",
    swarmKey,
    "",
    "By likely owning lane:",
    "",
    ...ownerTable(all),
    "",
    ownerKey,
];
writeFileSync(join(options.out, "summary.md"), summary.join("\n") + "\n");
writeFileSync(join(options.out, "located.md"), siteHeader + "\n" + siteRows(all.sites).join("\n") + "\n");
writeFileSync(join(options.out, "method-level.md"), causeHeader + "\n" + groupRows(all.groups).join("\n") + "\n");
// The group column is appended last, so readers that index the earlier columns keep working.
writeFileSync(join(options.out, "located.tsv"), "rank\tblocks\towner\tstatus\tmethod\til\tcategory\tdetail\tgroup\n" +
    all.sites.map((s, i) => [i + 1, s.count, s.owner, s.status, s.method, s.il, s.category, s.detail, s.swarm].join("\t")).join("\n") + "\n");
console.log(summary.join("\n"));

if (options.trace.length) {
    // DLL entries the traces show the app binding (module names normalized as the census writes them).
    const normalize = dll => dll.toLowerCase().replace(/\.dll$/u, "");
    const executed = new Set();
    for (const path of options.trace)
        for (const event of JSON.parse(readFileSync(path, "utf8")).events)
            if (event.entry && event.found !== false) executed.add(normalize(event.module) + "!" + event.entry);
    // The P/Invoke stubs for those entries, and every method on the census's reach path from Program.Main to each.
    const onPath = new Set();
    let stubs = 0;
    for (const method of census.methods) {
        if (!method.pinvoke || !executed.has(normalize(method.pinvoke.dll) + "!" + method.pinvoke.entry)) continue;
        stubs++;
        for (let at = method; at && !onPath.has(idOf(at)); at = byId.get(at.reachedFrom)) onPath.add(idOf(at));
    }
    const path = classify([...onPath].map(id => byId.get(id)));
    // QCalls bind inside the runtime, so the traces don't show them. As the closest approximation, a QCall stub called
    // directly by a method already on an executed path counts as likely executed: with --edges (tools/CallEdges) through real
    // call edges, otherwise only where the census reached it from such a method. They are reported apart, with whether a
    // launch registry answers them (Stage 401's mirror of the launch registries).
    const { registryKeys } = await import("../../demos/stage-401-winforms-startup-imports/registry-keys.mjs");
    const registered = registryKeys();
    const callees = new Map();
    if (options.edges)
        for (const line of readFileSync(options.edges, "utf8").split(/\r?\n/u)) {
            const [caller, callee] = line.split("\t");
            if (callee && onPath.has(caller)) callees.set(callee, true);
        }
    const qcalls = census.methods.filter(m => m.pinvoke && normalize(m.pinvoke.dll) === "qcall" &&
        (options.edges ? callees.has(idOf(m)) : onPath.has(m.reachedFrom)));
    const qcallEntries = [...new Set(qcalls.map(m => m.pinvoke.entry))].sort();
    const unregistered = qcallEntries.filter(entry => !registered.has("qcall!" + entry));
    const codeList = list => list.length ? list.map(entry => "`" + entry + "`").join(", ") : "none";
    const report = [
        `Executed paths, from ${options.trace.length} trace(s): ${executed.size} distinct DLL entries bound, matching ${stubs} P/Invoke stubs ` +
        `in the census. Their reach paths from \`Program.Main\` hold **${onPath.size} methods**, of which **${path.blocked} don't compile** ` +
        `(-2: ${path.minusTwo}, -1: ${path.minusOne}; ${path.unjudged} unjudged).`,
        "",
        "These are a lower bound on what the app runs: one reach path per method (the first the census found), P/Invoke paths only " +
        "(QCalls bind inside the runtime and aren't traced), and no managed-only work between native calls.",
        "",
        ...groupTable(path),
        "",
        ...ownerTable(path),
        "",
        "QCalls called directly from executed-path methods (likely executed, not traced): **" + qcallEntries.length +
        "** distinct, of which **" + unregistered.length + "** no launch registry answers: " + codeList(unregistered) + ".",
        "",
        "Located sites on executed paths, by methods blocked:",
        "",
        siteHeader,
        ...siteRows(path.sites),
        "",
        "Method-level causes on executed paths:",
        "",
        causeHeader,
        ...groupRows(path.groups),
    ];
    writeFileSync(join(options.out, "executed.md"), report.join("\n") + "\n");
    console.log("\n" + report.slice(0, 14).join("\n"));
}

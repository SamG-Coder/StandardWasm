# WinForms blocking sites

How far the unchanged WinForms reference app (Stage 72) is from compiling. Every distinct place where compiling its reach from
`Program.Main` stops is listed here, not only the first whole-program stop. The data comes from the Stage 117 census, and
lane E built the report for #329.

## All reached methods

Census of main `6c3754d0`. Whole-program stop: `[System.Private.CoreLib, MethodDef 2591, IL 0x003e]` (instance field ldflda). 28344 methods are reached from `Program.Main`.

- **21435 reached methods don't compile** (-2: 21135, -1: 300). Each counts once, at the first site its compile stops.
- **1068 distinct located sites** block **5670** of them.
- **416 method-level causes** block **7189**.
- **8576 are unjudged:** the census can't compile them as a standalone export, so it has no verdict on their bodies.

By swarm group:

| Group | Located sites | Methods they block | Method-level causes | Methods they block | Methods blocked |
| --- | ---: | ---: | ---: | ---: | ---: |
| G1 | 215 | 2665 | 0 | 0 | **2665** |
| G2 | 117 | 442 | 0 | 0 | **442** |
| G3 | 0 | 0 | 123 | 753 | **753** |
| G4 | 161 | 477 | 2 | 2 | **479** |
| G5 | 165 | 657 | 46 | 1543 | **2200** |
| G6 | 54 | 177 | 2 | 641 | **818** |
| G7 | 108 | 346 | 0 | 0 | **346** |
| G8 | 0 | 0 | 1 | 3507 | **3507** |
| G9 | 43 | 237 | 8 | 151 | **388** |
| G10 | 21 | 234 | 0 | 0 | **234** |
| G11 | 130 | 298 | 1 | 2 | **300** |
| other | 54 | 137 | 233 | 590 | **727** |
| **Total** | **1068** | **5670** | **416** | **7189** | **12859** |

Groups follow #329 comment 7364524594. G1: address-taken locals and arguments. G2: value-type receiver calls and field ldflda. G3: method-level managed byrefs and pinned locals. G4: dispatch, ldftn, constrained. G5: generics and linked call targets. G6: type initializers, exception filters, runtime internal calls. G7: casts, value-type newobj, ldtoken, explicit layout. G8: method-level with no distinguishing feature. G9: P/Invoke, COM, ObjectHandleOnStack, native structs. G10: span views and char pins. G11: -1 sites. other: no group's rule matches (for example declaring reference types).

By likely owning lane:

| Likely owner | Located sites | Methods they block | Method-level causes | Methods they block |
| --- | ---: | ---: | ---: | ---: |
| A | 182 | 593 | 239 | 1706 |
| B | 548 | 4054 | 169 | 1827 |
| C | 165 | 488 | 2 | 2 |
| C2 | 43 | 237 | 4 | 145 |
| G | 130 | 298 | 1 | 2 |
| ? | 0 | 0 | 1 | 3507 |
| **Total** | **1068** | **5670** | **416** | **7189** |

Owners are likely, from each site's category. A: startup compiler (type initializers, linked calls, generic definitions, declaring types). B: spans, managed byrefs, pins, field addresses and reflection. C: dispatch (virtual, interface, constrained, delegates). C2: interop (P/Invoke targets, COM, ObjectHandleOnStack, calli). G: -1 sites. ?: method-level with no feature the census can name.

Two methods, `System.Windows.Forms.SystemInformation::GetMenuFontForDpi` and `::GetMenuFontHelper`, crash the compiler at this SHA (`IndexOutOfRangeException` in `NativeAggregates.Load`, nested `NONCLIENTMETRICSW` aggregates; lane C2 is fixing it). This census counts them as uncompiled (-1, G11, cause "no site: compile threw"). The census tool caught the exception per method for this run only.

## Methods on executed paths

Executed paths, from 2 trace(s): 177 distinct DLL entries bound, matching 197 P/Invoke stubs in the census. Their reach paths from `Program.Main` hold **876 methods**, of which **617 don't compile** (-2: 606, -1: 11; 229 unjudged).

These are a lower bound on what the app runs: one reach path per method (the first the census found), P/Invoke paths only (QCalls bind inside the runtime and aren't traced), and no managed-only work between native calls.

| Group | Located sites | Methods they block | Method-level causes | Methods they block | Methods blocked |
| --- | ---: | ---: | ---: | ---: | ---: |
| G1 | 27 | 86 | 0 | 0 | **86** |
| G2 | 12 | 27 | 0 | 0 | **27** |
| G3 | 0 | 0 | 14 | 38 | **38** |
| G4 | 13 | 24 | 0 | 0 | **24** |
| G5 | 5 | 5 | 4 | 13 | **18** |
| G6 | 5 | 8 | 2 | 20 | **28** |
| G7 | 2 | 3 | 0 | 0 | **3** |
| G8 | 0 | 0 | 1 | 76 | **76** |
| G9 | 4 | 7 | 5 | 33 | **40** |
| G10 | 1 | 4 | 0 | 0 | **4** |
| G11 | 5 | 11 | 0 | 0 | **11** |
| other | 2 | 9 | 16 | 24 | **33** |
| **Total** | **76** | **184** | **42** | **204** | **388** |

| Likely owner | Located sites | Methods they block | Method-level causes | Methods they block |
| --- | ---: | ---: | ---: | ---: |
| A | 8 | 17 | 22 | 54 |
| B | 46 | 125 | 17 | 44 |
| C | 13 | 24 | 0 | 0 |
| C2 | 4 | 7 | 2 | 30 |
| G | 5 | 11 | 0 | 0 |
| ? | 0 | 0 | 1 | 76 |
| **Total** | **76** | **184** | **42** | **204** |

A reach path is the first one the census found from `Program.Main`, so a few paths pass through callers the app doesn't run
(for example an FTP request). Treat the executed-path counts as an order of magnitude.

## Complete lists

- [Every located site](winforms-blocking-sites/located.md) ([TSV](winforms-blocking-sites/located.tsv)), ranked by methods blocked.
- [Every method-level cause](winforms-blocking-sites/method-level.md).
- [Executed-path sites and causes](winforms-blocking-sites/executed.md).

## Reading the counts

- Each blocked method counts once, at the first site its compile stops: in its own body or in a callee's. Fixing a site uncovers
  the next stop in each method it blocked, so the count is a ceiling on the work behind a site, not a number of independent bugs.
- Unjudged methods can't be compiled as standalone exports. Their bodies are judged only inside a caller's compile.
- The owners are likely lanes, from each site's category.

## Regenerating

```
node demos/stage-117-winforms-census/run.mjs
node tools/blocking-sites/blocking-sites.mjs --census artifacts/winforms-census/census.json --sha <main sha>     --out docs/winforms-blocking-sites     --trace demos/stage-401-winforms-startup-imports/recorded/startup-imports.win-x86.json     --trace demos/stage-401-winforms-startup-imports/recorded/interaction.win-x86.json
```

The tool is Node only. It reads the census and lane F's recorded traces and opens no window.

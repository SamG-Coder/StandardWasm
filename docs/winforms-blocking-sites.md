# WinForms blocking sites

How far the unchanged WinForms reference app (Stage 72) is from compiling. Every distinct place where compiling its reach from
`Program.Main` stops is listed here, not only the first whole-program stop. The data comes from the Stage 117 census, and
lane E built the report for #329.

## All reached methods

Census of main `cfa71682`. Whole-program stop: `[System.Windows.Forms.Primitives, MethodDef 553, IL -1]` (P/Invoke target). 28344 methods are reached from `Program.Main`.

- **21450 reached methods don't compile** (-2: 21155, -1: 295). Each counts once, at the first site its compile stops.
- **1078 distinct located sites** block **5674** of them.
- **416 method-level causes** block **7200**.
- **8576 are unjudged:** the census can't compile them as a standalone export, so it has no verdict on their bodies.

| Likely owner | Located sites | Methods they block | Method-level causes | Methods they block |
| --- | ---: | ---: | ---: | ---: |
| A | 182 | 557 | 241 | 1717 |
| B | 556 | 4151 | 168 | 1837 |
| C | 163 | 441 | 2 | 2 |
| C2 | 41 | 230 | 4 | 146 |
| G | 136 | 295 | 0 | 0 |
| ? | 0 | 0 | 1 | 3498 |
| **Total** | **1078** | **5674** | **416** | **7200** |

Owners are likely, from each site's category. A: startup compiler (type initializers, linked calls, generic definitions, declaring types). B: spans, managed byrefs, pins, field addresses and reflection. C: dispatch (virtual, interface, constrained, delegates). C2: interop (P/Invoke targets, COM, ObjectHandleOnStack, calli). G: -1 sites. ?: method-level with no feature the census can name.

## Methods on executed paths

Executed paths, from 2 trace(s): 177 distinct DLL entries bound, matching 197 P/Invoke stubs in the census. Their reach paths from `Program.Main` hold **876 methods**, of which **618 don't compile** (-2: 607, -1: 11; 229 unjudged).

These are a lower bound on what the app runs: one reach path per method (the first the census found), P/Invoke paths only (QCalls bind inside the runtime and aren't traced), and no managed-only work between native calls.

| Likely owner | Located sites | Methods they block | Method-level causes | Methods they block |
| --- | ---: | ---: | ---: | ---: |
| A | 8 | 16 | 22 | 54 |
| B | 48 | 128 | 17 | 42 |
| C | 13 | 24 | 0 | 0 |
| C2 | 4 | 7 | 2 | 31 |
| G | 5 | 11 | 0 | 0 |
| ? | 0 | 0 | 1 | 76 |
| **Total** | **78** | **186** | **42** | **203** |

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

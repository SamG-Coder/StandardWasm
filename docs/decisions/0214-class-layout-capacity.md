# 0214 · Class layout capacity

Status: accepted (lane A, #329, WinForms-compiles milestone #614)

## Context

The native trapping build of the unchanged WinForms app (`npm run winforms:traps`) compiled every reachable
method, recording 465 traps. It then ended with status -2 and no location (`[module]`). An instrumented build traced
it to `ObjectLayouts.Reserve`: `registry[0] >= MaxClasses`. The class layout registry held 4096 layouts, and the app
needs more.

A class layout id is `FirstClass + index`, with `FirstClass = 1024`. Several verifier keys are derived from an id by
adding a base:

| Key | Base | Range with 4096 layouts |
|---|---|---|
| Value span (decision 0211) | 16384 | 17408 to 21503 |
| Reference span (decision 0213) | 24576 | 24576 + String |
| Reference location | 32768 | 33792 to 37887 |
| Flat inline-array location | 40000 | 41024 to 45119 |
| SIMD vector and pair tags | 46000, 46200 | to 46280 |
| Wide tuple keys | 46400 to 46402 | |

All of these keys must stay below 65536: `FieldAccess` packs a field's storage key into 16 bits, and value
locations start at 65536.

## Decision

`MaxClasses` is 15000, so layout ids are [1024, 16024). Placeholders follow at [16024, 17048), below the value spans.
The derived ranges move so they remain disjoint and below 65536:

| Key | Base | Range |
|---|---|---|
| Value span | 16024 | 17048 to 32047 |
| Reference span | 32048 | 32048 + String |
| Reference location | 32768 (unchanged) | 33792 to 48791 |
| Flat inline-array location | 47768 | 48792 to 63791 |
| SIMD vector tags | 63800 | to 63880 |
| SIMD pair tags | 64000 | to 64080 |
| Wide tuple keys | 64200 to 64202 | |

The first version of this decision used 12288. The plain trapping WinForms build registers 8589 layouts, but its
`--collect-stops` build, which also compiles every former -1 site, filled 12288 and ended with -2 at `[module]`.
15000 is the most these ranges allow: four id-sized ranges plus placeholders and fixed keys below 65536.

Per-class tables sized by `MaxClasses` (finalizer slots, virtual dispatch, interface tests) grow with it. The
registry's field map starts after `MaxClasses * Width` header slots.

## Evidence

The WinForms native trapping build (`npm run winforms:traps`) registers 8589 class layouts with this change, and its
module-level -2 is gone. Its `--collect-stops` build fits in 15000 and produces a 28.9 MB module that loads in Edge. An ordinary-library stage with more than 4096 generated classes is still to come: compiling
4500 generated classes through the self-hosted compiler's per-byte JS transport ran Node out of memory, and that is
too heavy for the shared test machine. Verify, the self-compile fixed point and the stages for every moved key range
pass: 104, 138, 320, 323, 330, 358, 629, 642, 647, 559, 555 and 28.

## Consequences

- 15000 is the most the 16-bit key space allows with these ranges. A larger program would need a wider
  storage field in `FieldAccess`, or keys that are not derived from layout ids.
- A program that exceeds the limit still ends with a -2 at `[module]`. A later change could locate it at the method
  whose type reservation failed.

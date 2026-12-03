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

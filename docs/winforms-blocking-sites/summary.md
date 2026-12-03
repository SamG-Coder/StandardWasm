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

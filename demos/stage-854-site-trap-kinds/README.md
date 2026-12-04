# Stage 854: site traps name the failing receiver kind

Issue #232, lane C3b (Claude). Builds on decision 0196 (site traps) and lane A's Stage 796 (naming the first failing
class).

A virtual call site whose dispatch cannot bind every receiver keeps the receivers that bind, and traps for the rest. That
trap message named a receiver only when a single class layout failed. Every other site trap said only "for some receiver
types". Triaging the 12 dispatch traps of the WinForms trap list (#232) therefore needed a diagnostic rebuild. The
message now names the kind of receiver whose case failed (`SiteTrapKinds`, passed by each `VirtualDispatch` failure
point):

| Kind | Message text |
| --- | --- |
| runtime Type descriptor (decision 0110) | `runtime Type descriptors (decision 0110: no Type-subclass slot body)` |
| host object at a root `Object` site | `host objects, which have no Object arm` |
| boxed enum | `boxed enums` |
| boxed struct that doesn't override the root method | `boxed structs without their own override (ValueType's default body)` |
| boxed struct whose own body doesn't bind | `boxed structs whose own body does not bind` |
| struct or enum array as a collection interface | `struct or enum arrays (no SZArrayHelper member for their element)` |
| primitive array, boxed primitive, string arm, root body | the matching text in `SiteTrapKinds.cs` |

The fixture's three kernels each have one such site. In each kernel, receiver 0 binds and receiver 1 is the kind:

- **`HostObject`:** `EventArgs.Empty` reaches `Object.ToString` (as in Stage 559).
- **`EnumBox`:** a boxed enum reaches `IConvertible.ToString(IFormatProvider)`.
- **`ValueRoot`:** a boxed struct without its own `Equals` reaches `Object.Equals`.

`verify.mjs` builds each kernel with `CompileBundleTrapping` and requires exactly one site trap naming its kind. In Edge,
receiver 0 must return the x86 CLR's value with no trap. Receiver 1 must stop at that trap, and `\0trapMethod` must name it.
Set `STANDARDWASM_PRINT_TRAPS=1` to print every trap of each build.

```powershell
npm run demo -- stage-854-site-trap-kinds --no-rebuild
```

Stage 559's expected message now carries its kind: host objects.

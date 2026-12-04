# Stage 643 · Dispatch receivers

Run `npm run demo -- stage-643-dispatch-receivers` on Windows with the .NET 10 SDK, the x86 .NET 10 runtime and Microsoft Edge. The runner reads `artifacts/StandardWasm.Compiler.wasm` from the last `npm test`, or `STANDARDWASM_COMPILER_PATH`.

This is lane C2's work on the dispatch traps from #329. A plain trapping build of the WinForms reference app on main 8f00ffcb had 24 traps categorized as dispatch, and 10 of them came from the dispatcher itself. This stage covers two causes, behind 9 of those 10.

## Comparers by contravariance

`Dictionary.FindValue` and `TryInsert` call `IEqualityComparer<TKey>.GetHashCode` and `Equals` on a comparer whose exact type isn't known. `IEqualityComparer<in T>` is contravariant, so for each allocated comparer the dispatcher asks whether it also serves the receiver's `T` (decision 0159). In WinForms, `ObjectEqualityComparer<int[]>` and `<bool[]>` are allocated beside `IEqualityComparer<object>` and `<string>` receivers. `BundleConstraints.ReferenceConverts` returned -2 for any array argument, so all four sites trapped.

Now:
- **No conversion into an array:** no implicit reference conversion turns a non-array into an array (ECMA-335 I.8.7.1), so the answer is 0 and the array comparer gets no case.
- **Arrays into Object:**
  - Every array converts to Object.
  - A variant case may take array arguments as Object parameters, since a Wasm GC array is a subtype of `eqref`, which is how Object is represented.
- **Unchanged:** array-to-array covariance and arrays to `Array` or interfaces stay -2.

`Kernels.ArrayComparerBesideObjectComparer` allocates a comparer over `int[]` and one over Object, and calls both through a generic `Probe<T>(IEqualityComparer<T>, …)`. It compiles strictly and matches the CLR. Main stops with -2 at the `Equals` call.

## Enum boxes at IConvertible, IFormattable and root ToString sites

Under decision 0196, one reachable enum box made the whole site trap. There's no enum body for these slots, and an enum box must not reach a primitive box arm or the root Object arm. As a result, `AppContextConfigHelper.GetInt32Config` trapped on a string switch, and `ValueStringBuilder.AppendFormatHelper` trapped while formatting an `int`.

Now only enum receivers trap:
- **Interface sites:** an enum box needs no new test. Box arms compare the box's element tag exactly, and an enum's tag is never a primitive element; class arms test class layouts. So the enum box falls through to the site's trap.
- **Root `Object` sites:** a guard arm ahead of every arm (`EnumGuard`) sends an enum box to the trap. Otherwise the root arm would print the integer where the CLR prints the name.

Strict builds are unchanged: each site is still a located -2. The trap list still names these sites, until enum `IConvertible` and `IFormattable` bodies exist.

[Stage 818](../stage-818-boxed-enum-conversions/README.md) then gave enum boxes the `IConvertible` members that `System.Enum` implements as its underlying value's (`ToInt32` among them). `ConvertibleReceiver`'s site no longer traps, and its enum receiver matches the CLR. [Stage 900](../stage-900-boxed-enum-text/README.md) then sent `ObjectText`'s enum box at the root `ToString` to a synthesized formatter that prints the CLR's name, so that site no longer traps either.

| Site | Receivers (`which` 0–3) | Strict | Trapping build in Edge |
| --- | --- | --- | --- |
| `Receivers.ConvertibleReceiver` | boxed `int`, boxed `double` 12.5, boxed `short`, `DayOfWeek.Friday` | -2 at the `IConvertible.ToInt32` call | 0–2 match the CLR, and 3 stops at trap 1 |
| `Receivers.ObjectText` | `Bird`, `"text"`, boxed `true`, `DayOfWeek.Monday` | -2 at the `Object.ToString` call | 0–2 match the CLR, and 3 stops at trap 1 |

Before this change, all four receivers stopped at the trap. Since Stage 784 a `String` receiver at an interface site has its own arm; the fixture keeps its four receivers. That arm brings String's `ToInt32` closure into the trapping build: 141 more method traps elsewhere in CoreLib, none of them reached here.

## Not covered here

- **`Type.FilterNameImpl` (`MemberInfo.get_MemberType` on a type descriptor):** a decision 0188 member, left for a follow-up.
- **The 14 method-level traps:** these are listed on #329.

# Stage 784 · Strings at interface call sites

Run `npm run demo -- stage-784-string-interface-receivers` on Windows with the .NET 10 SDK, the x86 runtime and
Microsoft Edge. Build the compiler first, either with `npm test` or natively, and point `STANDARDWASM_COMPILER_PATH` at
it.

From G4's startup trap list (#232): `AppContextConfigHelper.GetInt16Config` @128 calls `IConvertible.ToInt16` on
configuration data, which arrive as strings. Interface dispatch gave String no arm: `VirtualDispatch` added one only
at root `Object` sites. String has a compiler-owned layout and is never a recorded allocation, so the class loop never
saw it either. A string at any interface site (`(IConvertible)data`, `(IComparable)o`, `IEnumerable<char>`,
`IEquatable<string>`) fell through to the dispatcher's `unreachable`, even in strict mode, where nothing was diagnosed.

The fix has three parts:

- **Dispatch.** `VirtualDispatch.ExpandString` gives each interface site whose interfaces String implements a String
  arm, bound once per site. A failure to bind is a located -2, or a site trap in trapping mode.
- **Body selection.** `VirtualSlots.SelectStringInterfaceBody` selects String's implementation from its CoreLib
  TypeDef: an explicit MethodImpl first (the `IConvertible` members), then the public method whose name and signature
  match in the interface's closed context (`IEquatable<string>.Equals`).
- **Verification.** `IEquatable<string> e = "ab"` has no cast in IL, so verification sees a String where the interface
  is expected. That was a deliberate -2 while no arm existed. Interface layouts now record whether String implements
  them (`ObjectLayouts.IsStringInterface`, set when the layout completes), and `Assignable` accepts a string there.

The kernels compile with run-time traps (decision 0180), as the WinForms startup does. String's conversion bodies reach
CoreLib culture data that these kernels never run. Node and Edge must return the x86 CLR's 7 results:

- `GetTypeCode` as `GetInt16Config` tests it, including a null configuration value;
- `ToBoolean`, `ToChar` and `ToString` through `IConvertible`;
- `IEquatable<string>.Equals` and `IEnumerable<char>` enumeration without a cast;
- one `IConvertible` site shared by a string, an `int` box and a class.

The same runner fails with `unreachable` on the compiler before this change.

Not covered here:

- `GetInt16Config` itself passes `NumberFormatInfo.CurrentInfo`. That getter, and culture-sensitive members such as
  `string.CompareTo` and `IConvertible.ToInt16` on a string, reach the current culture's data, which is a separate
  stop. Past the dispatch, the row stops there.
- `castclass ICloneable` on an Object is -2: arrays implement `ICloneable` too.
- `List<string>.Sort(StringComparer.Ordinal)` stops elsewhere.

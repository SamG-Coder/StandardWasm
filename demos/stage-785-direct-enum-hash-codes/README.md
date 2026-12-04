# Stage 785 · Enum hash codes through the enum's own token

Run `npm run demo -- stage-785-direct-enum-hash-codes` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft
Edge. Build the compiler first, either with `npm test` or natively, and point `STANDARDWASM_COMPILER_PATH` at it.

Lane A reported `Mode.B.GetHashCode()` on a `[Flags] enum Mode` (#232). C# compiles it to
`ldloca; constrained. Mode; callvirt Object::GetHashCode`, with the enum's own TypeDef as the constrained token.
Stage 683 handled the generic form, `constrained. !!T` with T an enum. That form arrives as a TypeSpec and keeps its
enum identity. The direct token went through `RegisterType`, which returns an enum's underlying storage, so
`ConstrainedValueCalls` never saw an enum and the call was -2.

The fix has two parts:

- **ConstrainedValueCalls.** A TypeDef or TypeRef constrained token now asks for enum identity (`enumIdentity`, as
  `EnumFormatting` already does for the same token). A primitive token keeps its scalar path. Stage 683's rule then
  applies: an `int`/`uint` enum hashes through the Int32 cell, and a `long`/`ulong` enum through the Int64 cell.
- **BundleConstraints.** `where T : Enum` and `where T : struct, Enum` written in an application name
  `System.Enum` through a platform TypeRef. Only CoreLib's own TypeDef was recognized, so an enum argument then failed
  the class-constraint path: enum keys have no class layout that derives from `System.Enum`. Both spellings now admit
  an enum argument.

The x86 CLR runs the same DLL as the oracle, and Edge must return its 5 results: a constant and a local flags enum, a
`uint` enum (`0xFFFF_FFF0` hashes to a negative `int`), a `long` enum (low ^ high word, including a negative value), and
both constraint spellings. The same runner fails with -2 at `FlagsConstant` on the compiler before this change.

Not covered here: narrow enums (`byte`, `sbyte`, `short`, `ushort` underlying types) keep their own storage, so their
`GetHashCode` stays a located -2, as in Stage 683. `Enum.CompareTo(object)` is a separate member that doesn't appear on
the WinForms startup trace.

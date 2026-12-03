# Stage 680 · Root Object slots and identity hashes

Run `npm run demo -- stage-680-root-object-slots` on Windows with the .NET 10 SDK, the x86 runtime
and Microsoft Edge. Build the compiler first, either with `npm test` or natively, and point
`STANDARDWASM_COMPILER_PATH` at it.

`Equals`, `GetHashCode` and `ToString` on an `Object`-typed receiver now dispatch over every value
that can reach them: allocated classes, strings, boxed primitives and arrays
([decision 0163](../../docs/decisions/0163-root-object-slots.md)).
`RuntimeHelpers.GetHashCode` gets each object's identity hash from a host table
([decision 0162](../../docs/decisions/0162-object-identity-hash.md)). `String.GetHashCode` runs
CoreLib's Marvin-32 with a host seed.

The fixture is an ordinary .NET 10 library, and the x86 CLR runs every kernel as the oracle. Identity
hash values are unspecified, and CoreCLR's differ from run to run, so those kernels report
properties:
- the value is stable and nonzero, and agrees between `RuntimeHelpers.GetHashCode` and
  `Object.GetHashCode`
- null gives 0
- values fit CoreCLR's 26-bit range
- 64 objects give no collisions

String hashes are exact. The runner fixes the Marvin seed, and the oracle computes CoreLib's own
`Marvin.ComputeHash32` with it for an empty string, odd and even lengths, non-ASCII text, and a
hash reached through an `Object` receiver.

The `Object`-receiver kernels cover reference equality, an overriding class, a string, a boxed
`int`, an array, a `Type` value and `ToString`. Edge must match all 19 results.

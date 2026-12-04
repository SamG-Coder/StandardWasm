# Stage 256. Nominal enum boxes

Run `npm run demo -- stage-256-nominal-enum-boxes` to compare the same
.NET Standard fixture on Windows x86 CLR, Node and Edge.

Boxing preserves the exact enum identity for type tests and GetType.
The scalar payload retains the original integer element type for checked
unboxing, including the CLR's matching underlying-type conversions.
The fixture covers object identity, signedness, narrow and wide payloads,
nullable object input, and CoreLib interface membership.

Managed addresses returned by `unbox` require a separate implementation.
Since [Stage 900](../stage-900-boxed-enum-text/README.md), the root
`Object.ToString` on a boxed enum prints the enum's name through a
synthesized formatter, so `VirtualToString` matches the CLR (it was a
located diagnostic before).

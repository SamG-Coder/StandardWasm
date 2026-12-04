# Stage 793 · Array bounds on `Array` values

Run `npm run demo -- stage-793-array-bounds` on Windows with the .NET 10 SDK, the x86 runtime, Node and Microsoft Edge.

`Array.GetLowerBound`, `GetUpperBound` and `GetLength` start with CoreLib's
`RuntimeHelpers.GetMultiDimensionalArrayRank(Array)`, which reads the object's MethodTable. Collection `CopyTo`
implementations call `GetLowerBound(0)` on their destination. In the plain WinForms trapping build, that method was a
trap (#232 startup row #2654), reached from `Array.GetLowerBound`.

The rank is 0 for every CLI vector, and the methods then take their single-dimension path. Behind decision 0218's
`ArrayValueGuard`, every `Array` value that reaches the call is a vector, so CoreLib's own call lowers to a null
check, the guard and the constant 0 (`ArrayValues.MultiDimensionalRank`). The rank-2 branch still calls
`GetMultiDimensionalArrayBounds`, which compiles as a method trap that never fires.

The kernels compare with the x86 CLR in Node and Edge:
- bounds of `string[]`, of class-element and empty arrays;
- `GetLowerBound(1)` (IndexOutOfRangeException);
- `ArrayList.CopyTo`;
- the same in a module that builds a rank-2 `int[,]`.

They compile as a trapping build, as WinForms is built, and each run must leave `\0trapMethod` at 0.

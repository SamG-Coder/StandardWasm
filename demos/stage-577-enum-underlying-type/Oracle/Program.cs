// Stage 577 (#329 swarm G4, decision 0188: Type.GetEnumUnderlyingType). Run on the 32-bit CLR: its runtime directory supplies the
// CoreLib and facades the Wasm runner bundles, and its results are the expected values.
OracleSupport.RequireX86();
string evidence = args[0], fixture = Path.GetFullPath(args[1]);
OracleSupport.WriteOracle(evidence, OracleSupport.BundleFiles(fixture, "netstandard", "System.Runtime", "System.Private.CoreLib"),
    OracleSupport.KernelCases(fixture, "EnumUnderlyingType.Kernels"));

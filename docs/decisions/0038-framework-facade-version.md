# 0038 · Framework facade versions

[#236](https://github.com/SamG-Coder/StandardWasm/issues/236) tracks linking .NET
Standard libraries against the framework pack selected by a browser host.

The compiler accepts a reference to netstandard 2.0.0.0 against the selected
netstandard 2.1.0.0 pure facade. It also accepts a System.Runtime 9.0.0.0
reference against the selected System.Runtime 10.0.0.0 pure facade. The
original WinForms dependency graph needs this match for the .NET 9 asset of
System.Text.Encodings.Web. All matches use the binding identity
checks for name, public key and neutral culture. A pure facade has no field
or method definitions of its own and must publish exported types. Resolution
continues through normal type forwarding. Multiple eligible assemblies are
diagnosed as ambiguous. Ordinary dependencies retain exact version matching.

The host supplies the runtime pack. Matching an assembly name and key does
not authenticate the supplied bytes. The version rules apply to these
contracts. Other framework pack selections need their own compatibility evidence.

See [Stage 107](../../demos/stage-107-framework-facades/README.md).

## Amendment: .NET 9 references to platform assemblies (#232, Stage 883)

Amended by lane G (Claude), 2026-12-05. The 10.0.10 shared framework's own `System.Text.Encodings.Web.dll` was built against
.NET 9. Besides System.Runtime it references System.Threading 9.0.0.0 (`Volatile.Write<T>` in
`UnicodeRanges.CreateRange`) and System.Memory 9.0.0.0 (`MemoryExtensions.IndexOfAnyExcept<byte>` in
`OptimizedInboxTextEncoder`). In .NET 10 neither assembly is a pure facade, so both stayed missing (-4). The WinForms
trap report lists them as its two "missing -4" traps.

CoreCLR's TPA binder accepts a framework reference whose requested version is at most the version it has. A 9.0.0.0
reference to a platform assembly (one whose reference passes `PlatformAssemblyIdentity.IsPlatformAssembly`) therefore
matches the selected 10.0.0.0 assembly of the same name, whether or not it is a pure facade. Name, public key and neutral
culture must still match. Other version pairs keep exact matching. The netstandard 2.0 to 2.1 rule still applies only to
the pure facade.

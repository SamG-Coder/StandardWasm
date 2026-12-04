# 0232 · Host AppContext properties before Main

Status: proposed in #232 (Claude, swarm G1), coordinator choice (A).

## Problem

The combined WinForms run first trapped in `AppContext.GetBaseDirectoryCore` [CoreLib MethodDef 3111, IL 0x0C],
`callvirt Assembly.get_Location` on `Assembly.GetEntryAssembly()`. `AppContext.BaseDirectory` reaches it only when
`AppContext.GetData("APP_CONTEXT_BASE_DIRECTORY")` is null. On the CLR it never is, because hostfxr calls
`AppContext.Setup(keys, values, count)` before `Main` with the app directory. This runtime never set any host
property, so `s_dataStore` stayed null.

## Rule

A launcher asks for one export by adding the manifest record `[row 0][name "\0setAppContextData"]`
(`HostAppContextData`). `EntryPoints.Read` skips the record, and the compiler then:

- compiles CoreLib's own `static void AppContext.SetData(string, object)`;
- registers the `String[]` layout;
- appends the export `"\0setAppContextData"(String[] pair) -> ()`, whose body calls `SetData(pair[0], pair[1])`.

The `String[]` parameter makes the module export the `Main`-argument builders (`EntryArgumentsWasm`):
`\0newArguments`, `\0newString`, `\0setStringCodeUnit` and `\0setArgument`. The host builds each pair with them.

The stage-74 launcher (`setHostAppContextData`, `appBaseDirectory` in `companions.mjs`) requests the export for
every bundle launch. Census `--trap-entry` requests it for the trapping builds `winforms:traps` runs. Before
`run`, the launcher sets `APP_CONTEXT_BASE_DIRECTORY`, as hostfxr does: the launch directory plus the entry
assembly's folder, with a trailing separator. The launch directory is decision 0097's mount root
`C:\StandardWasm\App`, or a platform's own `currentDirectory`. A module built without the request, or from a bundle without
CoreLib (the built-in framework only), has no export, and the launcher sets nothing.

Only this key is set. hostfxr's other properties (`TRUSTED_PLATFORM_ASSEMBLIES`, `APP_PATHS`, ...) are added
when something on a run's path reads them.

## Why it's exact

The value goes into the same `Dictionary<string, object>` that `Setup` fills, through CoreLib's own `SetData`.
`GetData`, `BaseDirectory` and a later `SetData` of the same key behave as on the CLR; Stage 709 replaces the
key and restores it. Nothing is folded at compile time. `GetBaseDirectoryCore` keeps its located diagnostic for
a host that sets nothing: a trap in a trapping build, or a -2 in a plain build, which still reaches it
statically.

`AppContext.Setup` itself isn't exported. Its `char**` arrays would have to live in the module's heap, which a
JS host can't allocate from (decision 0138).

## Evidence

[Stage 709](../../demos/stage-709-host-app-context/README.md) launches an ordinary executable that reads
`AppContext.BaseDirectory`, `GetData` and `SetData`. The run goes through `runManagedEntry` as a trapping
launch, with the x86 `System.Private.CoreLib` and `System.Runtime`. Windows x86 sees its publish folder. Node
and Edge see `C:\StandardWasm\App\`, and a platform-supplied directory overrides it. Every check passes in all
three.

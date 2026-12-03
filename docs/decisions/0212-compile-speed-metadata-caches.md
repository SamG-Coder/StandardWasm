# 0212 · Compile speed: metadata scans and read caches

Status: accepted for #329 (Claude, lane C3b). The number was assigned by the coordinator.

## Problem

`npm run winforms:traps` timed out after 3,600 s compiling WinForms in Edge, while the native build takes about 17 minutes. A mid-size input was profiled in headless Edge through CDP: Stage 599's calendar entry, whose reach covers most of CoreLib. Its time went to work the compiler repeated, not to slow code:
- scanning millions of flags per method;
- walking whole metadata tables to find one row;
- re-parsing the same table header on every access.

## Decision

Each change gives the same answer as before. Generated modules are byte-identical: the benchmark's module, the self-compile generations, and every non-runner stage.

1. **Unresolved-local flags** are sized by the local signature's own count (`SignatureTypes.LocalCount`), not by the shared frame buffer. The frame-sized array was allocated and scanned for every method with locals: 61.8 billion flags in one build, half of its native time.
2. **CoreLib primitive definitions** (`ArrayTypeRefs.CoreDefinition`, a scan of every TypeDef) are cached per compile on `BundleImages`, per image and element (`CoreDefinitions.Find`).
3. **Sorted tables** use binary search, as the CLR's metadata reader does, when the tables stream's Sorted vector marks them sorted:
   - **InterfaceImpl (by Class):** `InterfaceImplementations.Range` gives each owner's run to the four loops that filtered every row by owner.
   - **GenericParamConstraint (by owner):** `GenericParameters.Check` visits only the run of the parameters it checks, and moves `deferred[0]`/`deferred[3]` to it, so every `ReadDeferred` loop walks the same rows.
   - **Unsorted tables** are still scanned whole.
4. **Header and column reads are memoized per image:**
   - **`MetadataTableRows.ReadCounts`:** the present tables, their row counts and the cursor of a successful read.
   - **`AssemblyReferences.TypeSpecBlob`:** the TypeSpec table's start and count.
   - **`ObjectLayouts.Owner`:** the validated FieldList or MethodList column, then a binary search. A column that isn't ascending keeps answering -1 for every member, as the scan did.
   - **How they're shared:** the caches are small static slot arrays of immutable entries, published whole. Parallel compiles in one process (the Stage 117 census uses `Parallel.ForEach`) share them without locks, and a lost slot only means reading again.
   - **Keys:** entries are keyed by the image array and its tables stream; images are never written after loading.
   - **No static constructor:** the arrays are allocated on first use. A field initializer would add one, and the compiled code runs the class's initialization check on every call into it (measured).
   - **Retention:** the slots can keep a few images alive after their compile ends.
5. **Profiling names:** `STANDARDWASM_FUNCTION_NAMES=1` in `tools/PortableCompiler.Driver` turns on decision 0106's opt-in name section, now for single-module compiles too, such as the self-hosted compiler itself. Default output is unchanged.

## Measurements

The bundle is Stage 599's calendar entry (5 assemblies, 15.0 MB, 119 traps, a 2.89 MB module).
- **Native:** `tools/CompileTiming` on the .NET 10 JIT.
- **Edge:** headless Edge 158.0.4370.45 running the self-hosted compiler, `scripts/bench-compile.mjs`.
- **Machine:** Windows 11 x64; one run each, best of the native runs.

| Step | Native | Edge | Edge/native |
| --- | ---: | ---: | ---: |
| main c4d660ac | 55.0 s | 305.8 s | 5.6× |
| 1 · unresolved-local flags | 27.6 s | 207.8 s | 7.5× |
| 2–3 · CoreLib definitions, sorted InterfaceImpl | 10.6 s | 68.7 s | 6.5× |
| 4 · GenericParamConstraint runs, ReadCounts | 7.6 s | 52.6 s | 6.9× |
| 5 · TypeSpec table, no static constructors | 7.5 s | 44.2 s | 5.9× |
| 6 · owner columns | 5.7 s | 36.1 s | 6.3× |

That is 9.6× faster natively and 8.5× in Edge. The self-compile in Edge (`scripts/self-compile-check.mjs`) still reaches its fixed point; the self-hosted compiler compiles itself in 7.8 s.

## Not done

- **Code generation.** Edge remains about 6× slower than the .NET JIT. The profile is now spread across many small metadata readers, so no single code-generation change stands out.
- **The method shape is a likely next step.** Each method is a dispatch loop over a state local, declares a fixed pool of about 270 locals, and makes explicit null and bounds checks for the CLR's exceptions. Those are its remaining Edge-specific costs, and they need their own measurements.

## Amendment: repeated work across demand passes

A whole-program build repeats its pass from the start for each new demand (`MethodCompiler.CompileProgram`'s `Reemit` loop). The WinForms trap entry on main 815922ab takes 35 passes, and the last ones took 2.2 s each. Batching demands within a pass changes the module (lane G's finding), so the pass count stays the same. Instead, work that gives the same answer in every pass is done once. Stack samples of the native build (`dotnet-stack`) put 70% of a pass in the interface checks, which re-read metadata headers.

1. **Hashed memo slots.** The 16-slot round-robin `ReadCounts` memo missed on every read for this bundle: it has 58 images, and the interface and primitive lookups loop over all of them.
   - Both memos now use 256 slots (`MetadataMemo`), hashed from the image's length and its PE TimeDateStamp, with four probe slots.
   - The stamp is needed because facades often share a length (five of 15,696 bytes here). A deterministic build derives the stamp from the content, so it tells them apart.
2. **`CompressedTables.FindWithHeaps` is memoized** like `ReadCounts`: the MethodDef count, layout and heaps of a successful locate. Each image is located once per compile, not once per call. That was 18,549 locates per build; it is now 58.
3. **`BundleConstraints.FindPrimitive`** caches its answer on `BundleImages`, per primitive element. It looped over every image for every primitive argument of every interface check.
4. **`AssemblyBundle.FindOwner`** caches its match on `BundleImages`, per caller image and AssemblyRef row. The key is the reference fields the match reads: version offset, name, key kind, key start and key length.
   - Only matches are kept. A -4 also records the missing reference, so failures run again.
5. **`RuntimeInterfaceTests.Bind`** keeps its answer per interface layout for the rest of the pass, including the "requires exact stack type" and failure answers. Before, only a successful plan was kept. Its reservations and variance mark are already made by the first call.
   - **Not cached across passes:** its primitive matchers can reserve layouts through generic arguments, and skipping a reservation would renumber layouts.
6. **`BundleConstraints.ValidateInterface`** keeps its answer per closed interface identity and depth for the rest of the pass, keyed on the pass's objects table. CoreLib's generic-math bounds were proved again for every primitive of every interface test.
   - The first call's reservations are already made.
   - **No memo while a layout is being reserved** (`LayoutDepth`, or a CRTP base's placeholder): an unfinished class can answer differently once its reservation completes.
7. **Census start sizes.** `CompileBundleDetailed` and `CompileBundleTrapping` start their -3 retries at the size the trap entry needed in the previous run (`traps.json`'s `capacity`). A -3 retry repeats every demand pass.
   - The trapping build also starts no lower than the entry verdict's size. It compiles the same entry and reaches at least as far.
   - Census `--trap-entry` now also writes the exact `bundle.bin` and `entries.bin`, so `tools/CompileTiming <bundle> <entries> <runs> --capacity <bytes>` can repeat the build alone.
   - CompileTiming writes the status, stop and trap list to `<bundle>.native.traps`, so two compilers' builds can be compared byte for byte.

### Results

Both compilers were run on the same bundle with `tools/CompileTiming`, one built against each. The outputs are byte-identical:
- **WinForms trap entry:** the report, meaning the status, stop location, all 44 traps and their messages.
- **Stage 599:** the 3,146,520-byte module and its 138 traps.

| WinForms trap entry (58 assemblies, 50.9 MB) | main 815922ab | this change |
| --- | ---: | ---: |
| Passes on a first run: entry verdict + trapping build (-3 retries included) | 40 + 45 | 40 + 35 |
| Passes on a rerun | 40 + 35 | 20 + 35 |
| Last pass of the trapping build | 2.2 s | 0.6 s |
| Trapping build alone (CompileTiming, both in one slot) | 47.0 s | 9.3–11.7 s |
| Trapping build in headless Edge 158 (self-hosted compiler) | 403 s | 72 s |
| Entry verdict, first run (-3 retries from 256 KB) | 15.3–16.8 s | 7.6 s |
| Census `--trap-entry`, wall time incl. publish and build: first run | 73 s | 23 s |
| Census `--trap-entry`, wall time incl. publish and build: rerun | 86 s | 20 s |

A successful pass is unchanged: the trapping build still needs 35 passes to its fixed point. The saved passes are -3 retries.

The wall times ran beside another slot's work, so they are approximate.

| Stage 599 (5 assemblies, 15.0 MB) | main 815922ab | this change |
| --- | ---: | ---: |
| Native, one run | 4.9–5.1 s | 3.7 s |
| Edge 158, self-hosted compiler | 31.2 s | 18.5 s |

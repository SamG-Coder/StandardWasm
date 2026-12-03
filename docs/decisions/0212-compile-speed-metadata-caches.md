# 0211 · Compile speed: metadata scans and read caches

Status: proposed for #329 (Claude, lane C3b). The number is provisional until the coordinator assigns one.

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

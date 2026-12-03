# 0165 · Native-frame prerequisites of `Image.FromStream`

Status: proposed by lane C2 of #329 (#448 phase 3). Stage 516 covers it. It applies decision 0178 (lane E)
and extends decision 0083 (typed native imports), decision 0071 (native struct layouts) and decision 0158 (lending native-frame
structs to `ref` parameters, lane A).

## Problem

A single-method probe of `Image.FromStream(MemoryStream)` stopped at three places, in order:

1. `PInvokeGdiPlus::GdipGetImageWidth(GpImage*, uint*)`: -2 at the P/Invoke. System.Private.Windows.GdiPlus
   names CsWin32's `GpImage` through a TypeRef, and a pointer to a TypeRef struct was always -2.
2. `Image::LoadGdipImageFromStream` IL 0x8 (`ldloca.s`, census row 195). It is
   `using ComScope<IStream> stream = …; LoadGdipImageFromStream(stream, …)`. The finally's
   `stream.Dispose()` writes the field through `op_Implicit(in ComScope<T>) : void**`, which is a proven
   native field borrow, so the local gets a native frame slot. The conversion at IL 8 is the static
   `op_Implicit(in ComScope<T>) : T*`, which wasn't proven. Decision 0158 then refused to lend the slot
   to it, because the call sits in a try whose finally also names the local.
3. `Image::CreateImageObject` IL 5 (`conv.u`, -1, census rows 116/156/180/238 have the same shape).
   `ImageType type = 0; GdipGetImageType(image, &type)`. An enum local's frame type is its integer
   (I32), but it is declared as a value type, so the frame-cell rules, which admit I32 only for
   int32/uint32 declarations (a bool is I32 too), gave it no cell.

## Decision

1. **TypeRef pointees: decision 0178, not a new rule.** Lane E's decision 0178 (#526, Stage 535) resolves a
   P/Invoke pointee's TypeRef through the bundle and measures it in its defining assembly. It keeps CoreLib
   structs with pointer fields (the QCall handle structs) at -2. This PR carries 0178's `NativeThunks` change
   verbatim (identical hunks, so #526 and this PR merge in either order), and Stage 516's
   `CrossAssemblyPointees` adds GDI+'s case to 0178's evidence.
2. **Read-only static borrows.** `ScopedNativeReceivers` also proves a static member of the scoped
   type when:
   - its only parameter is an `in`/`ref` location of that type;
   - its body uses that argument only for field reads;
   - it takes no field address.

   The site is recorded as a read-only borrow. Such a callee never writes the lent value, so decision
   0158's write-back stores the bytes the slot already holds even if the call throws. The rule that the
   local stay inside the try protecting the call (and out of its handler) therefore doesn't apply to
   these calls. Every other 0158 rule still does: the shape, no earlier pointer, and no back edge.
3. **Enum frame cells.** An I32 local declared as a value type (`0x11`) is an int32/uint32 enum, never a
   Boolean. It gets the four-byte cell an `int` local gets. Narrow and 64-bit enums already had cells
   through their frame types.

## Semantics that differ from the CLR

None. The callee in item 2 reads a copy equal to the slot, and the copy is written back unchanged.

## Not covered

- `Image::GetAnimatedGifRawData`'s six-type `catch … when` filter (swarm G6), which FromStream reaches
  through its GIF branch.
- A borrow after a scoped call has already taken the slot's address (`RejectConversionAfterDispose`).
  `using` never produces it.
- A static callee that writes through its argument (`RejectWritingStaticBorrow`) keeps 0158's
  exception rule.

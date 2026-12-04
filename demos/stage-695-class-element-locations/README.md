# Stage 695 · Class element locations

To run it, use `npm run demo -- stage-695-class-element-locations` on Windows. You need the .NET 10 SDK, the x86 runtime, Node and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

## The problem

G4's startup trace (#232) runs `System.Windows.Forms.Layout.TableLayout.SorterObjectArray.QuickSort`, which sorts a `LayoutInfo[]`. Its swaps are tuple assignments, `(keys[i], keys[j]) = (keys[j], keys[i])`. C# emits each swap as:
- two `ldelema LayoutInfo`, one kept in a `ref` local and one on the stack;
- the two element reads;
- two `stind.ref`.

`ldelema` was supported only for `object[]`, value-type and primitive elements, so QuickSort @136 was -2.

## Why it needed its own representation

A `T&` keeps its verifier type, a reference location of `T`. Its Wasm value is the shared (owner, index) pair:
- Until now the owner was always the object cell, an `(array (mut eqref))`.
- A `T[]` of a class is its own `(array (mut (ref null $T)))` vector. Mutable Wasm arrays are invariant, so neither array type is a subtype of the other. A `T&` into a `T[]` can't pose as an object cell.

## What changed (`ClassElementLocations`)

- **Building the location:** `ldelema T` on a `T[]` of a class `T` builds the pair over the `T[]` vector itself.
  - The null and index checks run at the `ldelema`, as on the CLR.
  - No `ArrayTypeMismatchException` can arise. The array's static type is exactly that vector, and Wasm admits no subtype of it.
- **Reading and writing through it:** in a body containing such an address, `ldind.ref` and `stind.ref` through any `T&` test the owner. A `T[]` owner is read or written directly; any other owner takes the existing object-cell path.
- **Escape check:** callees don't have that test, so a location that may own a `T[]` must stay in its body. Every transition pushes at most one value, so a record can only consume the slots above its successor's depth minus one. If such a slot holds a `T&`, the body is a located -2, unless the record is one of these:
  - a local store, or a field or element read;
  - arithmetic;
  - `ldind.ref` or `stind.ref`.

  So passing the address to a call, returning it or storing it in a field stays diagnosed. A record without a reached successor (a return, a throw or a branch) counts as consuming its whole stack.

## Checks

The fixture is an ordinary net10.0 library. The x86 CLR runs it as the oracle, and Node and Edge must return its value for each kernel:
- **`SortCells`:** a struct sorter with the same quicksort and tuple swaps as TableLayout's `SorterObjectArray`, sorting seven cells with a tie broken by the comparer.
- **`RefLocalWrite` and `NullThroughLocation`:** a `ref` local into the array, read and written, including writing null.
- **`UnsealedElements`:** a swap over an unsealed element type holding a derived instance.
- **`IndexCheckedFirst` and `NullArray`:** the index and null checks happen at the `ldelema`, before the stored value is computed.
- **`MixedBackings`:** an element location and an object-cell `T&` (a class-typed local's address) in one body.
- **`RejectEscapingLocation`:** passing `ref cells[1]` to a method taking `ref Cell` stays -2.

# 0148 · Unmanaged vtable calls between the guest and the host

Status: proposed by lane C2 of #329 (issue #448, phase 2). Stage 428 covers items 1, 2 and 4;
Stage 429 covers item 3. It extends decision 0078
(managed function pointers), decision 0098 (host-callable entries), decision 0107 (one-word
values) and decision 0130 (retained delegate tokens). The coordinator agreed on #448 that
WinForms runs CoreLib's own `ComWrappers` unchanged, with these boundary capabilities.

## Problem

Every COM interaction in WinForms is an unmanaged `calli` through a vtable slot. Decision 0078
counted 3,450 such sites, all stdcall, in System.Windows.Forms.Primitives and
System.Private.Windows.Core. A slot holds one of two things:
- **A guest function:** an `[UnmanagedCallersOnly]` static whose address `ldftn` took. That's a
  table-2 slot, and it's how WinForms' COM-callable wrappers (IStream, IDropTarget, IAccessible...)
  fill their vtables.
- **A host function:** a token for something the browser host implements, such as GDI+, the
  `IUnknown` of a COM-callable wrapper, or a COM object the host activated.

Two narrow shapes reached the host before this decision: one argument, and the four-argument
cookie lookup (`NativeIndirectImports`). Everything else was a located -2. The host also could not
call a guest slot it read from a vtable, which it needs when GDI+ reads a managed `IStream`.

## Decision

1. **Token ranges.** A table-2 slot is below the table's size. Host tokens never are: the COM
   registry's tokens and the dynamic-library tokens (decision 0130) both start at `0x10000000` or
   above. A pointer value alone therefore says where the callee lives.
2. **Guest calls (`calli` with an unmanaged convention).** When every parameter and the result is
   an ABI word (decision 0107, `UnmanagedCallbackSignatures.AbiWord`), `calli` lowers to:

   ```
   if (pointer < table.size 2)  call_indirect (carrier of the call-site signature) 2
   else                         call standardwasm:native-call/<convention>:<abi>(pointer, word...)
   ```

   The guest branch passes the managed operands unchanged. An `[UnmanagedCallersOnly]` target keeps
   its lowered managed signature (decision 0098), which equals the call site's. The host branch
   unwraps one-word wrappers into words and wraps the result word back. The import name carries
   only the word ABI, for example `stdcall:i32(i32,i32,i32,i32)`. Other shapes stay a located -2.
3. **Host calls into guest slots** (phase 2b, Stage 429). For each word ABI used by an address-taken
   function (in practice an `[UnmanagedCallersOnly]` static), the module exports
   `standardwasm:callback:<abi>(slot, word...)` (`VtableDispatchers`). The
   dispatcher reads the slot's funcref (`table.get 2`) and tests it against each candidate function
   type of that ABI (`br_on_cast`). It boxes the words, calls the target, and unboxes the result. A
   slot of no candidate type traps, standing in for the CLR's undefined behaviour on a mismatched
   native call. The host calls a dispatcher only synchronously, inside an import (decision 0026).
   `guest-callbacks.mjs` binds the dispatchers when the instance exists and provides
   `callVtable(memory, object, slot, words)`: it reads the object's vtable from memory 0 and calls the
   slot through its dispatcher, or through the host registries when the slot holds a host token. The
   first consumers are shlwapi's `IStream_Read` and `IStream_Size` (`stream-helpers.mjs`), which call a
   guest IStream's Read and Stat exactly as Windows' shlwapi does. GDI+ reading a managed IStream
   (#448 phase 3) uses the same helper.
4. **One host dispatcher.** `standardwasm:native-call` resolves a token as a COM registry token (the
   existing receiver and vtable validation), then as a dynamic-library target. Any other value is a
   host error naming the token.

## Semantics that differ from the CLR

- A `calli` whose pointer is neither a slot nor a registered token is a host error; the CLR would
  crash on a wild native call.
- Calling a guest slot with the wrong signature traps in `call_indirect` or in the dispatcher,
  where the CLR's behaviour is undefined.
- An exception escaping an `[UnmanagedCallersOnly]` target reached from the host traps (decision
  0098); the CLR fail-fasts.

## Engine requirements

GC function-type casts (`br_on_cast` on funcref), reference types and `try_table`. All of these are
already required.

# 0127 · Managed delegates as retained callback tokens

Status: proposed by lane C2 of #329 (issue #360), Stage 421. It closes the "retained token" item that
decision 0098 left open. It builds on decision 0078 (table-2 function pointers), decisions 0088, 0091
and 0092 (delegate representation and invoke helpers), decision 0098 (host-callable entries) and
decision 0107 (one-word Win32 values).

## Problem

WinForms installs managed window procedures:
- `NativeWindow` keeps `WNDPROC _windowProc` (a delegate over an instance method) and converts it with
  `Marshal.GetFunctionPointerForDelegate`. It installs the pointer with `SetWindowLong(GWL_WNDPROC)` and
  chains to `_priorWindowProcHandle` with `CallWindowProc`.
- `NativeWindow.WindowClass` keeps `WNDPROC _windProc` and registers its pointer in `WNDCLASSW.lpfnWndProc`.

On CoreCLR the conversion creates a native-callable stub that stays valid while the delegate is alive.
The browser launch has no native code. Decision 0098's tokens only cover static `[UnmanagedCallersOnly]`
targets called synchronously inside the import that receives them. A window procedure is instead stored
by the host (class records, window records) and called later from `DispatchMessageW`, `SendMessageW`,
`CallWindowProcW` and `CreateWindowExW`.

Before this decision, `GetFunctionPointerForDelegate<WNDPROC>` was a -2 diagnostic inside CoreLib: the
generic overload's `castclass System.Delegate` on a delegate key.

## Decision

- **The lowering.** CoreLib's generic `static native int Marshal.GetFunctionPointerForDelegate<TDelegate>(TDelegate)`
  (`DelegatePointers.IsGenericPointer`) gets a pre-linked record body when `TDelegate` is a delegate key
  whose `Invoke` result and parameters are all ABI words (`UnmanagedCallbackSignatures.AbiWord`: `int`,
  `uint`, `nint`, `nuint`, pointers, or one-word wrappers such as `HWND`, `WPARAM`, `LPARAM`, `LRESULT`).
  The result may be `void`.

  ```
  ldarg.0; brtrue L
  ldstr "d"; newobj ArgumentNullException(string); throw   // the CLR's ThrowIfNull(d)
  L: ldarg.0; call retain_K; ret
  ```

  The body skips IL token linking, as decision 0083's native thunks do. Any other `TDelegate` is a -2
  located at that CoreLib method. The non-generic `GetFunctionPointerForDelegate(Delegate)` keeps its
  CoreLib body: its delegate type is known only at run time. It stops at the QCall wrapper
  `GetFunctionPointerForDelegateInternal` with a located -2. C# picks the generic overload for a typed
  delegate, which is how WinForms calls it.
- **One entry per delegate key** (`DelegatePointers.WriteEntry`), with its own table-2 slot:
  `entry_K(K delegate, word p1..pn) -> word`. It boxes each word into its `Invoke` parameter type (a
  `struct.new` for a wrapper) and calls the key's invoke helper. Through that helper, instance targets,
  open static targets and multicast lists behave as in managed code. It then unwraps the result.
- **retain_K(K delegate) -> i32** calls the host import
  `standardwasm:callbacks/retain:<result>(<words>)`, for example `retain:i32(i32,i32,i32,i32)` for WNDPROC.
  It passes the delegate and the entry (`table.get 2`). The Wasm import type is
  `(anyref, funcref) -> i32`. The name carries the entry's ABI, and the import sits in the typed native
  table (`scripts/native-imports.mjs` counts it as a table slot).
- **The host** (`callback-host.mjs`) registers the retained pair with the launch's dynamic-library host
  (`retainCallback`) and returns that token. It returns the same token when the same delegate instance
  is converted again, and a new token for any other delegate, as CoreCLR does (Stage 421 records both).
  A retained target answers `hasTarget`/`invoke` for any `stdcall:` or `platform:` signature with the
  same word count and result kind. Every word is 32 bits, and the entry reinterprets the bits as its
  own types. So the existing WNDPROC paths accept these tokens unchanged:
  - `registerClassW` and `setClassLongW`
  - `setWindowLongW`/`setWindowLongPtrW`
  - `callWindowProcW`
  - `createWindowExW` (its creation messages)
  - the USER32 typed entries `DispatchMessageW` and `SendMessageW`
- **Tokens** come from the dynamic-library handle space (0x40000000 and up). They never collide with a
  table-2 slot or an HWND, and they never name memory. A procedure token from `GetProcAddress` and a
  retained delegate are interchangeable wherever a WNDPROC is accepted.

## Semantics that differ from the CLR

- **Lifetime (documented deviation).** The CLR requires the caller to keep the delegate alive, and a
  pointer to a collected delegate is undefined behavior. WinForms keeps every such delegate in a field.
  The host holds each retained delegate, and its entry, until the launch ends. It never frees a token.
  So a launch that converts an unbounded number of distinct delegates grows without bound. Calling a
  pointer after the managed side dropped its delegate keeps working here instead of crashing.
- **Escaping exceptions.** As in decision 0098, the entry wraps the call in `try_table (catch_all)`
  followed by `unreachable`. A managed exception that escapes a window procedure ends the launch with a
  trap, as the CLR's fail-fast ends the process. Managed `catch` and `finally` blocks in the frames
  below (for example around `DispatchMessageW`) never observe it. WinForms catches exceptions inside its
  own `WndProc` callback, so this matters only for unhandled ones. Stage 421 checks the trap.
- **Calling convention.** The CLR honors `[UnmanagedFunctionPointer]`. The host's signature strings use
  the convention only as a label, since Wasm has no caller- or callee-cleanup. A cdecl delegate passed
  where Win32 expects stdcall corrupts the stack on Windows, and here it does not. That difference is
  observable only in a program that is already broken on Windows.
- **Synchronous calls only.** The host calls an entry only inside the import that is delivering the
  message (decision 0026's single-entry rule). That covers DispatchMessage, SendMessage, CallWindowProc
  and window creation. A host-initiated call from a timer or a promise continuation (a TIMERPROC, a
  webgpu.h callback) would have to enter through the decision 0057 export-entry wrapper. `SetTimer` with
  a TIMERPROC therefore stays a host diagnostic. A suspending import (JSPI `GetMessageW`) reached from
  inside a window procedure cannot suspend through the host's JavaScript frame. A modal loop inside a
  procedure must use `PeekMessageW`, as Stage 370's does.

## Engine requirements

The same as decision 0098: GC structs, reference types (`table.get`, `funcref` and `anyref` parameters)
and exception handling with `try_table`. Edge 158 passes Stage 421.

## Verification

`npm run demo -- stage-421-managed-window-procedures` runs an ordinary .NET 10 library. It covers:
- a class WNDPROC over a static method, registered with `RegisterClassW`
- an instance-method subclass WNDPROC, installed with `SetWindowLongW(GWL_WNDPROC)`, that chains with
  `CallWindowProcW` and `DefWindowProcW`
- two message-only windows driven by `SendMessageW` (including nested sends), `PostMessageW` plus
  `PeekMessageW`/`DispatchMessageW`, and `GetClassInfoW`

Edge replays 30 operations recorded on Windows x86 (`oracle.json`, message-only windows, never shown),
including every creation message each procedure sees. It also checks the null-delegate
`ArgumentNullException`, pointer identity, both located diagnostics and the escaping-exception trap.

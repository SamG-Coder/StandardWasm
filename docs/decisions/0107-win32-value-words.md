# 0107 · One-word Win32 values in the typed native import table

Status: proposed with Stage 370 (#329 lane C). Claude (lane C) wrote it on 2026-12-02. It extends
decision 0083 (typed native imports), and the thread message pump follows decision 0026 (JSPI).

## Problem

WinForms reaches 149 user32 entries through CsWin32 declarations such as
`LRESULT DispatchMessageW(MSG*)` or `BOOL GetMessageW(MSG*, HWND, uint, uint)`. Their handle and
result types are one-field structs passed by value: `HWND`, `BOOL`, `WPARAM`, `LPARAM`,
`LRESULT`, `HDC`, and enums such as `SHOW_WINDOW_CMD`. Decision 0083 lowered only scalars and
pointers, so every such entry was a -2. The workaround so far was a dedicated compiler binding per
entry (`Win32ModuleBinding`, `Win32NamedBinding`): a host import in `standardwasm:win32`, a
signature matcher and a body emitter. That pattern doesn't scale to the remaining entries, and
it puts host work into the compiler.

## Decision

The generic thunk of decision 0083 also accepts a **by-value value type**, as a parameter or a
result. It can be a TypeDef of the calling assembly, or a TypeRef that resolves through the
bundle (`AssemblyBundle.ClassIdentity`) to its defining TypeDef. WinForms.Primitives declares
its imm32 and comctl32 entries with `BOOL` and `HWND` from System.Private.Windows.Core, so the
TypeRef case is on the startup path (lane E's scan, Stage 373).

- An **enum** crosses as its lowered integer: i32, or i64 for a 64-bit enum.
- A **one-word wrapper** crosses as its single instance field. The wrapper must be sequential,
  not explicit, auto, byref-like or an inline array, with exactly one instance field declared in
  metadata as `int`, `uint`, `nint`, `nuint`, `void*`, `char*` or `byte*`. Static fields are ignored. Each crosses
  as an i32 on wasm32. The declared-field check is `NativeThunks.IsWordDefinition`, and the
  lowered layout check is `UnmanagedCallbackSignatures.AbiWord`.
  - **`void*` handles.** WinForms' real `HWND`, `HANDLE`, `HINSTANCE` and `HDC` (in
    System.Private.Windows.Core) and `HIMC` (in WinForms.Primitives) wrap `void*`. They are opaque
    handles, so they cross as the address-sized word, exactly like a `void*` parameter (decision
    0083 step 2). **Decision on HIMC:** it is a plain handle word. The host treats its value as an
    opaque IME context handle and never dereferences it.
  - **Excluded:** `void*` wrappers defined in CoreLib. Its QCall handle structs (such as
    `ObjectHandleOnStack` and `StringHandleOnStack`) address managed references and must not reach
    a host as a plain word (lane E's review). They stay -2. That exclusion has no fixture yet,
    because a library can't declare CoreLib's internal QCall types.
  - **String words (#329 decision, 2026-12-02).** CsWin32's `PCWSTR`/`PWSTR` (`char*`) and
    `PCSTR`/`PSTR` (`byte*`) wrappers cross as their address, exactly like a raw `char*` or `byte*`
    parameter. There's no marshalling: the callee reads or writes the caller's memory 0, as on
    Windows. Wrappers of other pointer types stay -2. Stage 373 checks `CharNextW`,
    `CharUpperBuffW` and `CharUpperBuffA` across two assemblies. The host implements them for ASCII
    only, and any other text is a diagnostic.
- An **unmanaged function pointer** (`ELEMENT_TYPE_FNPTR`, any calling convention) crosses as its
  table-2 slot (decision 0078), an i32. It is a parameter only. The host can't call a slot without
  a decision 0098 entry, so a registry function that would call back must diagnose a non-null
  value. `SetTimer` does this for TIMERPROC, which WinForms passes as null (Stage 372).
- Anything else stays a **located -2** at the P/Invoke's MethodDef. That covers a two-field struct
  by value, such as `POINT` for `WindowFromPoint`.

`NativeThunks.Describe` marks such a slot (`ValueWord`), and `LinkNativeThunk` resolves it from
the lowered signature. At the call (`CallNative`), a wrapper argument is materialized and read
with `struct.get 0`. A null representation is the default value, so its field is zero. A wrapper
result is rebuilt with `struct.new`. The import itself is still keyed `native:<DLL>!<entry>`.

**Dedicated bindings are tried first.** `Win32ModuleBinding.FindImport` still runs before the
thunk, so a declaration it matches keeps its `standardwasm:win32` import. A declaration it doesn't
match, such as WinForms' `SetActiveWindow` local extern function, now reaches the typed table
instead of stopping at -2. The registry then implements it with the same window state. A
dedicated entry the registry lacks raises `EntryPointNotFoundException` at the call. (An earlier
draft refused such declarations. That blocked the WinForms critical path at `SetActiveWindow`,
and it protected nothing: the stages that assert wrong-declaration diagnostics compile without
CoreLib, where every thunk is -2.)

**Missing host entries** raise `EntryPointNotFoundException` with the CLR's message naming the
entry and DLL, as decision 0083 specifies. A host registry entry is never a silent stub.

## Host

- `demos/stage-74-executable-entry/user32-host.mjs` supplies the `user32!…` registry entries. They
  share the launch's thread queue (`threadMessageQueue(windows)` in `window-messages.mjs`) with the
  Stage 74 `standardwasm:win32` leaves.
- **Suspending entries.** A registry function marked `suspending = true` becomes a
  `WebAssembly.Suspending` import (`scripts/native-imports.mjs`). Today that is only
  `GetMessageW`. It returns synchronously when a message is available. Otherwise it returns a
  Promise, so the guest entry must run under `WebAssembly.promising` (decision 0026). Without JSPI
  the host reports a diagnostic at instantiation.
- **Table indices.** The compiler's native table is the suffix of the import section, and it also
  holds the named `standardwasm:win32` leaves, `standardwasm:windows-version` and
  `standardwasm:fatal`. `nativeImports` now counts those slots, so the presence index of every
  typed entry after them is correct. Before this, a module that mixed a named leaf such as
  `peekMessageW` with a later typed entry asked `present` about the wrong slot.

## Consequences

- A new user32 or gdi32 entry needs one host function, with no compiler change, as long as its
  declaration uses scalars, pointers to same-assembly structs, enums and one-word wrappers.
- By-value multi-word structs, strings, arrays, delegates and wrappers from other assemblies are
  still separate steps.
- Window procedures in Stage 370 are host-registered scripts. Managed WNDPROCs called back from
  `DispatchMessageW` need retained callback tokens (decision 0098's open item) and are a later
  lane C milestone.

## Verification

`npm run demo -- stage-370-thread-message-pump`, `stage-371-window-geometry`, `stage-372-window-timers` and `stage-373-cross-assembly-words` (see their READMEs).

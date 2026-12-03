# 0190 · Init-only setter returns

Status: proposed by swarm group G5 of #329, Stage 580.

## Context

C# 9 emits an init-only setter (`{ get; init; }`) as an ordinary instance method whose return type
is `void modreq(System.Runtime.CompilerServices.IsExternalInit)` (ECMA-335 II.7.1.1 custom
modifiers). `SignatureTypes.Read` accepted a return modifier only for `ref readonly` returns, where
CoreLib's `modreq(InAttribute)` precedes a byref (`ReadOnlyReferenceReturns`). Any call to an
init-only setter, and the setter's own body, was therefore a -2. The WinForms census reaches them
in CoreLib (`FileStreamStrategy.set_IsDerived`, `ComObject.set_UniqueInstance`) and in
System.Text.Json's converter constructors.

## Decision

A return of `CMOD_REQD <IsExternalInit> VOID` reads as `VOID`. The modifier only restricts where C#
may call the setter. The CLR binds and calls it like any `void` method, so the generated call and
body are the same as for `{ get; set; }`.

`IsExternalInit` is matched by name and namespace (`System.Runtime.CompilerServices`) in any
assembly of the bundle. CoreLib declares it from .NET 5 on, and a .NET Standard library declares
its own internal copy, which C# matches by name in the same way. The `InAttribute` check keeps its
CoreLib-only identity. Any other return modifier, and `IsExternalInit` before anything but `VOID`,
stays a -2.

Stage 580 covers calls within one assembly (MethodDef targets), which is every census site.
A call through a cross-assembly MemberRef reads its signature through the same return path, but no
stage covers it yet.

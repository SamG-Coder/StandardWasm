# 0108 · Value construction inside try/finally

Status: proposed in #329 lane A (Claude).

Decision 0042 lowers `call S::.ctor` on a value-type local's address (Roslyn's in-place
construction, `ldloca s; <arguments>; call S::.ctor`) with a receiver-in, value-out ABI. The callee
receives the local's current aggregate and returns the constructed one, and the caller stores it
back. The local therefore changes only when the constructor returns.

On the CLR, a constructor that throws part way leaves its earlier field writes in the local. This
difference can only be observed by code in the same frame that reads the local after the throw.
Until now every such call inside any protected range was rejected with -2. That stopped the
unchanged WinForms app in `Control.CreateHandle` (`using ThemingScope scope = new(...)` inside
try/finally, #232).

## Rule

An in-place value constructor call at IL offset `pc` on frame slot `s` is lowered when, for every
exception clause whose protected range contains `pc`:

- the clause cannot resume the frame:
  - A finally clause can't. The exception leaves the frame once the handlers have run, so no
    later code in this frame runs.
  - A catch clause without a filter, whose handler contains no `leave`, can't either (added for
    #329, `Lock.TryEnterSlow`'s `catch { …; throw; }`). Its handler can only exit by throwing.
    That exception leaves the frame, or reaches an enclosing clause, which also covers `pc` and is
    checked on its own.
  - Other catch clauses and every filter clause resume the frame and stay rejected.
- the clause's handler body never names `s` with ldarg/ldarga/starg/ldloc/ldloca/stloc (in any
  form).

Calls outside every protected range keep the existing rule: the exception leaves the frame.

## Why the check is exact

- **Which instructions name a slot:** a handler names a frame slot only through those six
  instruction families. `BranchIl.Decode` maps them all to `Load`, `FrameAddress` and `Store`
  with the frame slot index. Later lowering passes rewrite records, so
  `ProtectedValueConstruction.MarkHandlerSlots` records the per-clause slot uses immediately after
  decoding, before any other pass. Bodies produced by other front ends (resource and CoreLib
  special cases) have no marks and keep the old rejection.
- **Aliases:** an alias of the local, such as a ref local, would be a managed byref stored in
  another slot. The address scan rejects those before this rule applies (#273).
- **Roslyn behavior:** Roslyn itself constructs into a temporary (`newobj; stloc`) when a handler
  reads the local, so the C# shapes this rule admits are exactly the ones Roslyn judged
  unobservable.

## Evidence

[Stage 376](../../demos/stage-376-protected-value-construction/README.md) compares same-assembly
and cross-assembly `using` scopes, nested finally clauses and a constructor that throws after one
field write with the x86 CLR in Node and Edge. It also checks a `using` scope constructed inside a
catch that cleans up and rethrows. Construction under a resuming catch or a filtered catch stays
diagnosed.

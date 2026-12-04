# Stage 776: intrinsic placeholder audit

Some CoreLib methods marked `[Intrinsic]` have an IL body that the JIT always replaces. The body only throws, or it
calls itself. For example, `RuntimeHelpers.IsBitwiseEquatable<T>` throws `InvalidOperationException`, which G1 found
(#232). If the compiler emitted such a body as written, a call that no lowering replaced would throw or recurse where
the CLR returns. That would be a silent failure.

The audit of the .NET 10.0.10 x86 CoreLib found 72 such methods. This stage covers every public one through its public
API. Each case must either:

- return the CLR's value, because the compiler lowers the call, or
- fail with a located -2 diagnostic, at the placeholder or at the caller.

The rules:

- **IntrinsicPlaceholders.** A non-virtual CoreLib `[Intrinsic]` method whose body never returns, or that calls itself
  with its own instantiation on a branch, is a located -2 at that IL offset. It is a trap in a trapping build.
  - A body that only forwards its arguments to itself keeps its existing path: the body lowerings (Interlocked's
    exchanges) and then SelfCallPlaceholders (Stage 478).
  - Virtual methods such as `Type.IsByRefLike` really throw for a `Type` subclass, so they are excluded.
- **IntrinsicEstimates.** `Math`/`MathF.ReciprocalEstimate` and `ReciprocalSqrtEstimate` lower to the exact
  `1/x` and `1/sqrt(x)`. `double`/`float.MultiplyAddEstimate` lowers to `a*b+c`. The estimate contract allows these
  values, and they are the JIT's own fallback.

The x86 CLR is the oracle, and the stage verifies in Edge:

```powershell
npm run demo -- stage-776-intrinsic-placeholder-audit --no-rebuild
```

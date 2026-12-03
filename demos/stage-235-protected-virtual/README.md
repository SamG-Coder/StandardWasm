# Stage 235 · Protected virtual methods on a closed declaring class

A generic class can call its own protected virtual method through an ordinary
closed MemberRef. The compiler resolves that declaration against the same closed
caller type and uses its existing virtual receiver and dispatch checks. The
receiver can be a compatible derived object, whose override is selected normally.
A null receiver raises the normal typed exception. A derived declaring class
may also call the base's protected virtual on a receiver of its own class (Stage 623).

The same .NET Standard assembly runs on x86 Windows CLR, Node, and Edge. The
fixture checks the original base body, a derived override, base and derived
objects passed through the same method parameter, and a caught null exception.
The final case calls the protected
method from a derived declaring class and returns the CLR's result.

Run the stage using the generated compiler.

```sh
npm run demo -- stage-235-protected-virtual
```

Results are written to `artifacts/stage-235-protected-virtual/results.json`.

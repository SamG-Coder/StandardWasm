# Stage 508 · Overloaded entry points

Run `npm run demo -- stage-508-overloaded-entry`.

Demo runners look an entry point up by name (`MethodNames.FindRow`). The lookup returned -1, which
callers report as "not found", whenever another method shared the name. That happened with an
overload, or with a private helper of the same name among the compiler sources a fixture links
(Stage 48's `Increment`, renamed in #409). Lane D2 hit it with a public method overloaded by a
private one.

When several methods share the name, the single **public static** one is now the entry. A name that
stays ambiguous, with no single public static match, returns -2, and the runner reports it as
ambiguous rather than not found. A unique name resolves exactly as before.

The fixture's public `Entries.Sum(int)` calls its private overload `Sum(int, int)` twice.
`Sum(20)` returns 102 from the generated module. On main, the lookup failed with "Fixture method
was not found".

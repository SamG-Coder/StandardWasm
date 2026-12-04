# Stage 654 — Escaped exception types

The WinForms Edge run (#232) ended with an unhandled managed exception the launcher could not
name: managed objects carry no type header (decision 0143), and every non-framework exception
travels on the generic `\0object` tag.

A trapping build (decision 0180) now also emits:

- an exported function `\0exceptionType` (eqref) -> i32 that `ref.test`s the object against every
  `System.Exception` layout in the module, most derived first, and returns its index (or -1);
- a custom section `standardwasm.exceptionTypes`: a vector of `Namespace.Name` strings in that order.

The launcher (`launch.mjs`) reads the payload of an escaped `\0object` exception through the export and
reports the type in its `exception` state; `npm run winforms:traps` prints it. Strict builds emit
neither, so their modules stay byte-identical.

Cases, an ordinary net10.0 library compared with the x86 CLR in Edge:
- **ThrowsDerived:** a user exception two levels below `Exception` (not its `InvalidOperationException` base).
- **ThrowsBase:** `InvalidOperationException`.
- **ThrowsWrapped:** a user `LayoutException` thrown from a catch block, wrapping the derived one.
- **Returns:** a strict build with no export, which returns the CLR's value.

```powershell
npm run demo -- stage-654-escaped-exception-types
```

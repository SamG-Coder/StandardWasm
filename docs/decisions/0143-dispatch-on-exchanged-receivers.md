# 0143 · Class dispatch on receivers that cross the export boundary

Status: proposed with Stage 490 (#426). Claude (lane H) wrote it on 2026-12-03. It amends
decision 0050 (runtime class dispatch).

## Problem

Decision 0050 dispatches a class virtual call whose receiver is not proven exact. It tests the
receiver against every class that reachable code allocates, from derived to base, and tail-calls
the selected override. Its closed-world guard was module-wide. If any export took or returned a
class, a class array, `Object` or a delegate, every unproven virtual call in the module returned a
located -2, including calls far from that export.

The Stage 117 census roots each reached method as its own export, and most have a class `this`.
So the guard put 493 own-body and 618 first-blocker methods into "virtual dispatch (receiver not
proven exact)" (#426). That included `SR.GetResourceString` → `ResourceManager.GetString`,
`Control.set_Visible` → `SetVisibleCore`, `SafeHandle.Dispose` and `Object.ToString`. A library
that hands objects to JavaScript and takes them back, such as a factory plus a consumer, couldn't
compile either.

## Decision

The guard is removed. Exports may exchange classes and class arrays, and unproven class receivers
dispatch over the same closed set as before.

- **Why the set is still closed.** JavaScript can't construct a Wasm GC struct. It holds only
  references that this module's exports returned, or wrote into objects it returned. Every such
  object was created by a `newobj` (or box) in reachable code. The allocation fixed point already
  spans every export in the manifest and the bodies they discover, so a receiver that came back
  from the host is one of the dispatcher's arms.
- **Outside the closed world.** A foreign Wasm instance can declare canonically equal types,
  forge an object, and pass it in or store it into a returned object's mutable field. Its class
  then matches no arm, and the dispatcher's final `unreachable` traps. It is never routed to a
  guessed override. The trap ends the instance, and managed code can't catch it, as with the
  fail-fast of decision 0098. A forged object of a class that *is* an arm runs that class's
  override, which is the CLR behavior for an object of that class.
- **Unchanged diagnostics (located -2).** These stay -2:
  - interface-typed, value-type, span and storage export parameters, at the export boundary
  - a receiver bound that is a value type or unassignable to the slot
  - root `Object` slots other than `ToString`
  - root receivers mixed with delegates, `EventArgs`, `Module` or `Assembly`
  - boxed enums
  - widened Type descriptors (decision 0110)
  - an override that fails to bind or whose signature doesn't match
- **Unreached overrides** are never compiled, because no reachable code allocates their class.
  Stage 490's `Unreached.Area` throws on the CLR, and its body is absent from the module.
- `GetType` on an exported array or `Object` still uses the separate `externalVectors` rule. The
  host can supply arrays the module never typed.

The dispatcher shape is still decision 0050's `ref.test`/`ref.cast` chain with `return_call`.
That chain is standard Wasm GC plus tail calls, and Stage 490 runs it in Edge. A per-class type id
with `br_table`, or a vtable of `call_ref` targets, would need a header field in every object. That
is a layout change, left until a measured dispatch cost justifies it.

## Consequences

- The Stage 117 census no longer reports export-rooted methods in this category. A method whose
  closure allocates none of the receiver's classes now compiles to a dispatcher with no arms. Its
  call traps if it is ever reached, so the census counts it as "compiles" without exercising it.
  The census refresh in #426 records the new ranking.
- Exporting `Object`-typed parameters no longer blocks class dispatch. Root receivers still trap
  on non-managed values (for example an `i31ref` a host passes as `eqref`), through the same guard.
- Decision 0050's paragraph "Dynamic dispatch requires entry signatures that cannot exchange
  managed classes…" is superseded.

## Verification

`npm run demo -- stage-490-external-virtual-receivers --no-rebuild` with `STANDARDWASM_COMPILER_PATH` set
to a native build of the compiler. It covers abstract, virtual and interface-through-base slots on
parameters, fields and array elements, an override chain with a `base` call, a sealed receiver,
null receivers and an interface export parameter that stays diagnosed. Before this change the same
module returned -2 at `Shape.Measure` IL 0x0001.

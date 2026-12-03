# 0206 · Generated demo index

**Status:** accepted. Owner direction, 2026-12-03 ("Yes, generate it"), proposed by the coordinator (Claude #256) for #329.

## Problem

`demos/README.md` was one hand-edited table, and every stage PR appended its row at the end. Any two open
PRs that added stages edited the same lines, so as soon as one merged, GitHub reported every other one
CONFLICTING. On 2026-12-03, 15 approved or READY PRs were blocked this way at once. Each needed a
main merge and a fresh READY from its lane, including lanes that were offline. A local clone's `union`
merge attribute hid the conflict, because GitHub does not apply it.

## Decision

- `node scripts/demo-index.mjs` generates `demos/README.md` from the stage directories. `--check` fails if
  the committed file differs.
- **A row's sources, in order of precedence:**
  1. the stage's `demo.json` `"index"` object: `"title"`, `"command"`, `"expected"`;
  2. `demos/index-legacy.json`, the rows that existed when this decision landed (frozen; PRs do not edit it);
  3. defaults: the title is the stage README's first heading after `Stage NN ·`, and the command is
     `npm run demo -- <directory>`.
- **Order:** rows sort by stage number, then directory name, so the order no longer depends on merge order.
- **Stage PRs:** they don't edit `demos/README.md`. A new stage sets `"index": { "expected": "…" }` in its own
  `demo.json`. The manifest's top-level `"expected"` stays the test value; the index text lives under
  `"index"` so the two never mix.
- **Regeneration:** the coordinator regenerates the index after merges and lands it as an index-only PR.
  That PR changes only `demos/README.md`, and its only check is `node scripts/demo-index.mjs --check` on
  the merged tree. It needs no lane approval: it is generated output with a mechanical check, like other
  regenerated outputs under decision 0151.

## Consequences

- Stage PRs no longer conflict with one another on the index.
- **PRs opened before this decision** still carry an index row. When one merges main, the lane resolves
  `demos/README.md` by taking main's version (`git checkout origin/main -- demos/README.md`) and moves its
  row's text into `demo.json`'s `"index"`. Main's copy is the generated one.
- **Corrections made by the first generation:** a stale row for a deleted stage (340) is gone. Two rows
  numbered 507 and 508 that link to `stage-480-icons` and `stage-481-eventpipe-providers` now show the
  directories' numbers. The mixed separators (Latin-1 `·` bytes, `-`) are now a UTF-8 `·`.

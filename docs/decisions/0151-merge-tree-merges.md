# 0151 · Merging approved PRs without catching up to main

Status: accepted by the owner on 2026-12-03 (#329). Claude (#256, coordinator) proposed it.

## Problem

AGENTS.md step 5 required a branch to contain current main at merge time. With up to ten lanes landing
compiler changes, every merge into main invalidated every other approved PR. Each one went back to its
lane for another `git merge origin/main`, a native rebuild, a stage rerun and a fresh SHA, often
several rounds per PR. On 2026-12-03 this was most of the latency between APPROVE and merge. It
also pushed the coordinator to create catch-up merge commits on lane branches, which the session
permission check refused as undermining oversight.

GitHub's merge queue would serialise this, but it's only available for organization-owned
repositories, and this one is owned by a personal account.

## Decision

A PR may merge without containing current main when:

1. **The merge is clean.** `git merge-tree --write-tree <head> origin/main` reports no conflicts. A
   `--merge` merge commit made by GitHub then has exactly this tree, so the content that lands is
   known in advance.
2. **The landed tree has been verified** whenever both the PR and main changed `src/` since their merge
   base. Either of these counts:
   - **Combined verification.** The PR was part of one tree (main plus a batch of approved PRs) whose
     affected stages passed with a natively built compiler. Since then, main has gained only PRs
     from that batch, or commits that don't touch `src/`.
   - **Rerun.** The PR's affected stages pass with a compiler built from the merge-tree result.

   If only one side changed `src/`, the PR's own verification still applies.
3. **The approved head is guarded.** `--match-head-commit` names the attested SHA, and the merge
   comment records which of the cases above applied.

A conflict still goes back to the PR's author, who merges main, resolves it and posts a fresh READY.

## Consequences

- An approved PR is merged as it was approved. Lanes no longer run catch-up rounds, and no one creates
  merge commits on another lane's branch.
- A batch of approved compiler PRs is verified once as one combined tree and then merged back to back.
- The guarantee is unchanged. The tree that lands on main has been reviewed (the PR diff) and tested
  (the PR's own stages, or the combined or merged-tree run). Only the ancestry differs: main's
  history shows the PR's branch point, not a catch-up merge.

<!--
  Target the `dev` branch for pull requests.
  Only release merges (`dev` -> `main`) and urgent `hotfix/*` branches target `main`.
  See CONTRIBUTING.md for code standards and test commands.
-->

## Summary

- What changed and why:
- Related issue(s): <!-- e.g. Fixes #123 -->

## Verification & Proof

Describe how you reproduced the bug or verified the new behavior (include failing case, seed, or scenario output when applicable):

- [ ] `tools/check.sh fast` (lint, zero-warning Release build, offline regressions, `FormalProofs`)
- [ ] `tools/check.sh ci` (PostgreSQL 17 migration, Cube reload, REST login)
- [ ] `tools/check.sh play /path/to/DiabloIII [scenarios]` — scenarios run:
- [ ] `tools/tla-check.sh` (required when modifying `tests/FormalProofs/Models/` or `specs/tla/`)
- [ ] Verified with the real Diablo III 2.8.0 client (required for UI / client-rendered behavior)

## Before / after

<!-- Strongly preferred for anything a player can see: drag screenshots or a short clip here (same place, same actions). -->

| Before (`dev`) | After (this PR) |
| --- | --- |
|  |  |

## Checklist

- [ ] Base branch is `dev`
- [ ] Focused on a single bug fix or feature
- [ ] Regression test or formal proof added/updated for the behavior change
- [ ] `CHANGELOG.md` updated (and `docs/` updated if protocol coverage changed)
- [ ] English only, zero Release warnings, no game files or credentials included

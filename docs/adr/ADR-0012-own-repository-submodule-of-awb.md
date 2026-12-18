# ADR-0012: The editor is its own repository, a submodule of AWB

- **Status:** Accepted
- **Date:** 2026-12-18
- **Deciders:** Gautam
- **Tags:** repository, packaging

## Context

After ADR-0011 the editor stands alone. It should have its own history, CI and releases. NuGet publishing and the switch
of AgentWorkBench (AWB) to package references are not set up yet, and AWB's project references, solution entries and
asset imports point at `src/Client/Editor`.

## Decision

- The code lives in **`achieveai/Editor`** (private), with its history split out of AWB (the folder's history starts
  from AWB PR #301's content).
- **AWB takes it as a git submodule at the same path, `src/Client/Editor`.** Every project reference, solution entry
  and asset import in AWB keeps working unchanged, and AWB builds as before. The submodule is not recursive; AWB's CI
  checks out only that one.
- **A later step** publishes the three packages to NuGet and switches AWB to package references, with a source switch
  as for LmDotnetTools (AWB ADR-0016). Until then, the submodule pointer is the pin: an editor change reaches AWB by a
  pointer bump commit.
- The demo, its pages, its Playwright keyboard E2E tests and its own copies of third-party libraries move with the
  editor. AWB keeps the product's Edit-mode E2E tests.

## Alternatives considered

- **Switch AWB to packages now.** Needs the feed and a publish flow that are not ready; blocks the split.
- **Subtree or copy.** Loses the separate history, or leaves two sources of truth.
- **Stay in AWB.** See ADR-0011.

## Consequences

- **Positive:** AWB's build is unchanged; the editor has its own CI and can take other hosts.
- **Negative:** a change that spans both repos needs two commits (editor first, then the AWB pointer); a clone needs
  `--recurse-submodules` (or `git submodule update --init src/Client/Editor`); a private submodule needs a token in CI.
- **Follow-ups:** NuGet publishing; then retire the submodule for package references.

## References

- AWB `docs/adr/ADR-0019` (the same decision from AWB's side); AWB PRs #229, #252, #273, #284, #301.

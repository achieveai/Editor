# ADR-0011: The editor is a component with a host-page contract

- **Status:** Accepted
- **Date:** 2026-12-18 (AWB PR #301)
- **Deciders:** Gautam
- **Tags:** packaging, build

## Context

The editor started as `src/Client/Editor` inside AgentWorkBench (AWB) with no reference to AWB. To move it to its own
repository it had to build, test and pack with nothing from AWB around it, and keep doing so.

## Decision

- **Own build root.** The repository has its own `Directory.Build.props/.targets`, `global.json`, `NuGet.config`,
  `.config/dotnet-tools.json` and `Editor.sln`, and imports nothing from above. Nothing in it may reach outside its
  folder.
- **Web files live beside their projects:** `Editor.Control/wwwroot` (`css/editor.css`, the default look for other hosts,
  and `js/awb-math.js`) and `Editor.Demo/wwwroot` (the dev pages and bundle). A host copies them (AWB's
  `EditorStaticContent.targets` does).
- **Three packages**, one version (`EditorVersion`): `AchieveAi.Editor.Core`, `AchieveAi.Editor.Control` (ships its
  `wwwroot` as `staticassets/` and a props file setting `EditorStaticAssetsDir`) and `AchieveAi.Editor.Core.Net`. No
  Demo or Tests package. NScript dependencies are exact.
- **The host page loads third-party libraries** (KaTeX, DOMPurify, smiles-drawer) and passes renderers in; the editor
  has no third-party JS.
- **CI** (`scripts/ci.ps1`, on GitHub's Windows runners) builds, runs both test suites with a gate that rejects a run that
  executed nothing or skipped anything, packs, and checks the packages' contents and dependencies.

## Alternatives considered

- **Keep it inside AWB.** No reuse, AWB CI carries editor cost, no package.
- **Fork the files into other products.** Drifts.

## Consequences

- **Positive:** a second host can take the packages; the editor has its own CI and history.
- **Negative:** two repos to keep in step until packages are published (see ADR-0012).

## References

- AWB PR achieveai/AgentWorkBench#301; this repository's `README.md` and `scripts/ci.ps1`.

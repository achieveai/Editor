# ADR-0002: Consume NScript via NuGet

- **Status:** Accepted
- **Date:** 2026-05-13
- **Deciders:** repo owner
- **Tags:** dependencies, build, nscript

## Context

[NScript](https://github.com/achieveai/NScript) is required for embedded scripting (see [ADR-0001](ADR-0001-architecture-overview.md)). It exists locally at `../NScript` and is packaged under the `Mcqdb.NScript.*` prefix (e.g. `Mcqdb.NScript.Sdk` is consumed as an MSBuild SDK by NScript's own projects). We have three plausible ways to depend on it.

The packages are currently served from a **local NuGet feed at `B:\sources\local-nuget-feed`** which mirrors nuget.org. The expectation is that the same packages will eventually be canonically published to nuget.org as well, but the local feed is **not** purely a pre-publish fallback — it stays load-bearing as the **fast dev-loop channel**: when a bug needs a fix in NScript itself, the maintainer rebuilds, publishes locally, and consumes the new package here with no network round-trip or nuget.org propagation delay. `NuGet.config` reads the feed path from the `LOCAL_NUGET_FEED` environment variable so the same configuration works across machines and on CI. Packages currently available on this feed:

| Package | Current pin | Notes |
| --- | --- | --- |
| `Mcqdb.NScript.Cs2Jsc` | **1.1.7** | dotnet tool; 1.1.0/1.1.1 had host bugs (csc argv leak, V8 ICU init failure); 1.1.2/1.1.4 failed with ERR0123; 1.1.5/1.1.6/1.1.7 all build cleanly; 1.1.6 turned two prior Cs2Jsc compiler-crash patterns into clean compile diagnostics; 1.1.7 unchanged from 1.1.6 on those bugs (see [docs/cs2jsc-crash-bugs.md](../cs2jsc-crash-bugs.md)) |
| `Mcqdb.NScript.Sdk` | 1.1.7 | MSBuild SDK |
| `Mcqdb.NScript.MsCorlib` | 1.1.7 | framework — embedded AST |
| `Mcqdb.NScript.Microsoft.CSharp` | 1.1.7 | framework — embedded AST |
| `Mcqdb.NScript.Sunlight.Framework` (+ `.Data`, `.UI`) | 1.1.7 | framework — embedded AST |
| `Mcqdb.NScript.SunlightUnit` | 1.1.7 | unit-test assertions |
| `Mcqdb.NScript.SunlightTestAdapter` | 1.1.7 | VSTest discoverer/executor for NScript tests |
| `Mcqdb.NScript.System.Core` | 1.1.7 | framework — embedded AST |
| `Mcqdb.NScript.System.Web` (+ `.Html`) | 1.1.7 | framework — embedded AST |

**NScript splits into two coupled families** and the pins reflect that:

- **Cs2Jsc dotnet tool** (`.config/dotnet-tools.json`) — patch-level releases that only touch the tool host (argv parsing, V8/ClearScript bundling, subcommand dispatch) move independently of the framework. As of 2026-05-21 the tool and the framework family are pinned together at 1.1.7.
- **Sdk + framework PackageReferences** (`global.json` `msbuild-sdks/Mcqdb.NScript.Sdk` and `$(NScriptPackagesVersion)` in `src/Client/Directory.Build.props`) — the framework DLLs embed pre-built ASTs that Cs2Jsc deserializes; this serialization format is not version-tolerant across incompatible bumps. Sdk version and framework PackageReference versions must always match each other.

Bumping rule: a host-only Cs2Jsc fix bumps just the tool. A framework rebuild that changes embedded ASTs bumps Sdk + every framework PackageReference together.

## Decision

We will consume NScript exclusively via **NuGet packages**, sourced from nuget.org when available and from the local feed otherwise. The repo's `NuGet.config` lists both, scoped via `packageSourceMapping` so only `Mcqdb.NScript.*` resolves from the local feed (the rest of the package universe stays pinned to nuget.org). No project references to `../NScript`, no git submodule.

## Alternatives considered

- **Project reference to `../NScript`.** Fast iteration when changing both repos in lockstep, but it couples AgentWorkBench's build to a sibling working tree and makes CI / clean-clone setup awkward. Also leaks NScript's transitive build complexity (custom MSBuild SDK, generated files) into our solution.
- **Git submodule under `external/NScript`.** Pins a specific NScript commit and keeps the build self-contained, but submodules add ceremony (recursive clones, detached-HEAD update flows) and we lose semver visibility — every bump is a raw commit hash, not a version.
- **NuGet packages (chosen).** Versioned, reproducible, decouples build graphs. Cost: we cannot make local-only edits to NScript and see them here without an intermediate publish step (local feed or pre-release version).

## Consequences

- **Positive:** clean dependency graph; CI cold-clone works with no extra steps; explicit semver tracking; NScript's build oddities stay inside its own packages.
- **Negative:** local NScript changes need a NuGet round-trip before they're consumable here. The configured local feed at `%LOCAL_NUGET_FEED%` (currently `B:\sources\local-nuget-feed`) is the documented dev-loop escape hatch — NScript's publish script writes there.
- **Operational:** every dev / CI machine must set the `LOCAL_NUGET_FEED` environment variable. If unset, NuGet skips the source with a warning and restore still works for whatever is also on nuget.org.
- **Follow-ups:**
  - The local feed is expected to remain even after NScript is canonically on nuget.org, because it keeps the bug-fix dev loop fast (rebuild → local publish → consume, with no nuget.org propagation latency). Revisit this ADR only if the local feed itself becomes an obstacle.
  - **SunlightTestAdapter is now published** as `Mcqdb.NScript.SunlightTestAdapter 1.1.0` to the local feed (2026-05-13). NScript-based unit test projects (per-ViewModel / per-Control `.Test` projects, the top-level `src/Client/Tests/` tree) are unblocked from the package-availability angle — wiring up the first test project remains TODO. Server tests and Playwright E2E tests are unaffected (they don't depend on this adapter).

## References

- NScript repo: `B:\sources\NScript` and <https://github.com/achieveai/NScript>
- Local feed contents: `B:\sources\local-nuget-feed\Mcqdb.NScript.*.nupkg`

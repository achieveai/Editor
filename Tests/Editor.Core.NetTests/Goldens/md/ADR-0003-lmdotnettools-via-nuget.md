# ADR-0003: Consume LmDotnetTools via NuGet

- **Status:** Accepted; amended by [ADR-0016](ADR-0016-lmdotnettools-source-submodule.md) (opt-in source build from a submodule)
- **Date:** 2026-05-13
- **Deciders:** repo owner
- **Tags:** dependencies, build, llm

## Context

LLM provider access (Anthropic, OpenAI, etc.) is needed by agents but should not pull provider SDKs directly into agent code — see [ADR-0001](ADR-0001-architecture-overview.md). [LmDotnetTools](https://github.com/achieveai/LmDotnetTools) provides unified abstractions and is available locally at `../LmDotnetTools`. It is packaged under the `AchieveAi.LmDotnetTools.*` prefix (version `1.0.28` when this decision was made; the current pin is in `src/Server/Directory.Build.props`).

As with [ADR-0002](ADR-0002-nscript-via-nuget.md), packages are currently served from the **local NuGet feed at `B:\sources\local-nuget-feed`** which mirrors nuget.org. The same `LOCAL_NUGET_FEED` env var drives both. The local feed is not a temporary pre-publish bridge — it stays load-bearing as the fast dev-loop channel for LmDotnetTools bug fixes (rebuild → local publish → consume, no nuget.org propagation latency). Packages available on the local feed today:

- `AchieveAi.LmDotnetTools.LmCore` — core abstractions.
- `AchieveAi.LmDotnetTools.LmConfig` — provider/model configuration.
- `AchieveAi.LmDotnetTools.AnthropicProvider`, `OpenAIProvider`, `ClaudeAgentSdkProvider` — concrete LLM providers.
- `AchieveAi.LmDotnetTools.LmEmbeddings`, `LmMultiTurn` — supporting capabilities.
- `AchieveAi.LmDotnetTools.McpMiddleware`, `McpSampleServer` — MCP integration.
- `AchieveAi.LmDotnetTools.Misc` — assorted utilities.

The local feed's available package set changes over time. The current AgentWorkBench source snapshot and its required package closure are documented in the root README.

## Decision

We will consume LmDotnetTools exclusively via **NuGet packages**, sourced from nuget.org when available and from the local feed otherwise — mirroring the decision in [ADR-0002](ADR-0002-nscript-via-nuget.md). No project references to `../LmDotnetTools`, no git submodule.

Provider-specific packages are referenced only by the project that wires up that provider — agent code itself depends only on the abstractions in `LmCore` / `LmConfig`.

## Alternatives considered

- **Project reference to `../LmDotnetTools/src/...`.** Same drawbacks as in ADR-0002 (coupling, build leakage), amplified by LmDotnetTools' larger surface area (16+ projects).
- **Git submodule.** Same submodule drawbacks as in ADR-0002.
- **NuGet (chosen).** Versioned and clean.

## Consequences

- **Positive:** consistent with ADR-0002; agent code depends only on abstractions, with provider packages opt-in per host project.
- **Negative:** local LmDotnetTools changes need a NuGet round-trip. The shared local feed (driven by `LOCAL_NUGET_FEED` — see ADR-0002) is the documented dev-loop channel — kept fast intentionally so a bug fix in LmDotnetTools can land here without waiting on a nuget.org push; `publish-nuget-packages.ps1 -LocalFeed` in the LmDotnetTools repo writes there.
- **Operational:** if a needed `AchieveAi.LmDotnetTools.*` package is not on the local feed, it must be published before this repo can reference it. Don't bypass with a project ref.
- **Follow-ups:**
  - When the first server project is added, decide which LmDotnetTools packages are referenced where. Capture in an ADR if the wiring is non-obvious (e.g. multi-provider routing).
  - The local feed is expected to stay even after LmDotnetTools is canonically on nuget.org (same rationale as ADR-0002 — fast bug-fix loop). Revisit only if it becomes an obstacle.

## References

- LmDotnetTools repo: `B:\sources\LmDotnetTools` and <https://github.com/achieveai/LmDotnetTools>
- Local feed contents: `B:\sources\local-nuget-feed\AchieveAi.LmDotnetTools.*.nupkg`
- Package prefix: `AchieveAi.LmDotnetTools.*` (version `1.0.28` at decision time)

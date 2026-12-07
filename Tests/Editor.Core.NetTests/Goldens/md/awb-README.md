# AgentWorkBench

A multi-agent orchestration workbench. Server-side agents are modeled as Orleans grains; clients drive them over WebSocket. Agent behavior is authored in C# and (where embedded scripting is useful) in [NScript](https://github.com/achieveai/NScript), and LLM integrations use [LmDotnetTools](https://github.com/achieveai/LmDotnetTools).

## Status

Pre-alpha. The foundational client↔server pipe is in place — a symmetric WebSocket RPC pipeline ([ADR-0009](docs/adr/ADR-0009-symmetric-rpc-over-websocket.md)) is now the only client-server channel: one `/rpc` socket per tab carries every call, plus topic subscriptions (`user.*`, `conversation.*`) for server pushes. The old JSON routes and the `/ws/*` sockets are gone.

## Tech stack

| Concern | Choice |
| --- | --- |
| Runtime | .NET 9 |
| Server-side actors | Microsoft Orleans 9.x |
| Web/API host | ASP.NET Core |
| Client ↔ server transport | WebSocket |
| Embedded scripting | NScript (via NuGet — `Mcqdb.NScript.*`, served from a local feed that mirrors nuget.org) |
| Client UI templates | Razor (`*.skin.cshtml`) via NScript's Razor front-end — see [ADR-0004](docs/adr/ADR-0004-razor-templates-for-client-ui.md) |
| LLM provider integrations | LmDotnetTools (via NuGet — `AchieveAi.LmDotnetTools.*`, served from the same local feed) |
| Decision records | ADR / MADR — see [`docs/adr`](docs/adr/) |

## Repository layout

```
AgentWorkBench/
├─ AgentWorkBench.sln
├─ Directory.Build.props         # common MSBuild props (TFM, lang, version)
├─ global.json                   # SDK pin + Mcqdb.NScript.Sdk version
├─ NuGet.config                  # nuget.org + local feed (Mcqdb.NScript.*, AchieveAi.LmDotnetTools.*)
├─ docs/adr/                     # architecture decision records (ADR-0001 … ADR-0009)
├─ scratchpad/                   # research notes (gitignored)
└─ src/
   ├─ Server/                                          # pure .NET 9 (not NScript)
   │  ├─ Directory.Build.props                         # shared Orleans + Serilog versions
   │  ├─ AgentWorkBench.Rpc/                           # wire format, dispatcher, connection, AspNetCore extensions (ADR-0009)
   │  │  ├─ Frames/                                    # 10 JSON frame POCOs + RpcJson + error codes
   │  │  ├─ Dispatch/                                  # RpcDispatcher + generic delegates + invocation context
   │  │  ├─ Connection/                                # RpcConnection + observer + RpcOptions
   │  │  ├─ Grains/IRpcConnectionGrain.cs              # grain interface (impl ships in Services/)
   │  │  ├─ Hosting/                                   # IConnectedSessionsRegistry for fanout
   │  │  └─ AspNetCore/                                # AddAgentRpc + MapAgentRpc extensions
   │  ├─ AgentWorkBench.Rpc.Tests/                     # xUnit — frame serialization + dispatcher error mapping (17 tests)
   │  ├─ ServiceHost/
   │  │  └─ AgentWorkBench.ServiceHost/                # Orleans silo only
   │  ├─ Web/
   │  │  └─ AgentWorkBench.Web/                        # ASP.NET Core + WS + Orleans client
   │  │     ├─ Hosting/AgentWorkBenchWebDefaults.cs    # composable extension; LocalHost reuses
   │  │     ├─ Rpc/                                    # /rpc handlers and topics, one folder per area (Conversations, Workspaces, ...)
   │  │     └─ RpcHandlers/                            # client log ingestion
   │  ├─ LocalHost/
   │  │  └─ AgentWorkBench.LocalHost/                  # silo + web in one process, separate IHosts (ADR-0005)
   │  ├─ Services/
   │  │  └─ AgentWorkBench.Rpc.Grains/                 # RpcConnectionGrain — Orleans observer routes server→client calls
   │  ├─ StaticContent/                                # shared neutral wwwroot tree (ADR-0007)
   │  │  └─ js/                                        # AgentWorkBench.js drops here from Client/Apps build
   │  └─ Tests/
   │     ├─ AgentWorkBench.Web.IntegrationTests/       # xUnit + WebApplicationFactory — full WS round-trip (6 tests)
   │     └─ E2ETests/                                  # xUnit + Playwright — drives LocalHost child process + Chromium (1 test)
   └─ Client/                                          # NScript (Mcqdb.NScript.Sdk → JS)
      ├─ Directory.Build.props                         # netstandard2.1, NScript framework packages, JsOutputDir
      ├─ Apps/
      │  └─ AgentWorkBench/                            # produces AgentWorkBench.js into Server/StaticContent/js/
      ├─ Services/
      │  └─ ApiServices/
      │     └─ Rpc/                                    # NScript RpcConnection + dispatcher + stream + error model
      ├─ ViewModels/                                   # (planned) MVVM view models + per-VM .Test projects
      ├─ Controls/                                     # (planned) reusable NScript controls + .Tests
      └─ Tests/                                        # (planned) high-level client tests
```

`StaticContent/` is the canonical neutral tree per [ADR-0007](docs/adr/ADR-0007-static-content-shared-across-hosts.md). Each host (Web, LocalHost) runs a `CopyStaticContentToOutput` MSBuild target that globs `StaticContent/**` and copies it into the host's output `wwwroot/` at build time. The NScript client emits `AgentWorkBench.js` directly into `src/Server/StaticContent/js/` (configured via `JsOutputPath` in `src/Client/Directory.Build.props`) so the same tree carries the compiled bundle through to every host's `wwwroot`.

The Playwright E2E test under `Tests/E2ETests/` requires Chromium — run once per machine:

```pwsh
artifacts/bin/AgentWorkBench.E2ETests/debug/playwright.ps1 install chromium
```

Client unit tests run under `dotnet test` once `Mcqdb.NScript.SunlightTestAdapter` is published to the local feed — see the test-adapter follow-up in [ADR-0002](docs/adr/ADR-0002-nscript-via-nuget.md).

## Building

**Prerequisites (one-time):**

1. .NET 9 SDK installed.
2. `LOCAL_NUGET_FEED` environment variable set — see [Local NuGet feed](#local-nuget-feed-required-for-mcqdbnscript-and-achieveailmdotnettools) below. Required: `Mcqdb.NScript.Cs2Jsc 1.1.2` (and the patches that came with it) is not yet on nuget.org and only resolves from the local feed. Without this, `dotnet tool restore` fails with NU1101.
3. On Windows with spaces in your user profile path: redirect `TEMP` / `TMP` to a space-free directory — see [TEMP must contain no spaces](#temp-must-contain-no-spaces-windows-specific-nscript-quirk) below.

Then:

```bash
dotnet --info        # confirm .NET 9 SDK
dotnet tool restore  # one-time: installs Cs2Jsc (the NScript compiler tool)
dotnet build
```

### TEMP must contain no spaces (Windows-specific NScript quirk)

NScript's SDK invokes `dotnet Cs2Jsc csc %*` from a `.cmd` wrapper. The C# compiler response file lives under `%TEMP%`, and the dotnet-tool launcher re-tokenizes the args and drops quoting — any space in `%TEMP%` splits the path and produces `CS2011: Error opening response file`. If your user profile path contains a space (`C:\Users\First Last`), redirect `TEMP` / `TMP` to a space-free directory before building:

```powershell
# PowerShell, session-only:
$env:TEMP = 'B:\temp\msbuild'
$env:TMP  = 'B:\temp\msbuild'
```

```bash
# Git Bash, session-only:
export TEMP='B:\temp\msbuild' TMP='B:\temp\msbuild'
```

Server projects (`AgentWorkBench.ServiceHost`, `AgentWorkBench.Web`, `AgentWorkBench.LocalHost`) are unaffected — only the NScript client projects route through the `.cmd` wrapper.

### NuGet feeds

NuGet.org serves the pinned LmDotnetTools release. The optional **local feed that mirrors nuget.org** also supports locally built NScript or LmDotnetTools packages. Point NuGet at it via the `LOCAL_NUGET_FEED` environment variable — `NuGet.config` reads `%LOCAL_NUGET_FEED%` directly.

```powershell
# Windows, persisted for the current user:
setx LOCAL_NUGET_FEED "B:\sources\local-nuget-feed"
# Or for the current PowerShell session only:
$env:LOCAL_NUGET_FEED = 'B:\sources\local-nuget-feed'
```

```bash
# Linux / macOS:
export LOCAL_NUGET_FEED=/path/to/local-nuget-feed
```

If `LOCAL_NUGET_FEED` is unset NuGet logs a warning and skips the local source — restore still works for any package that exists on nuget.org. See [ADR-0002](docs/adr/ADR-0002-nscript-via-nuget.md) and [ADR-0003](docs/adr/ADR-0003-lmdotnettools-via-nuget.md) for the rationale.

The agent runtime uses public **LmDotnetTools `1.0.37`**, built from source
commit `59289cf13c718a997721491f25231bb07fac28e0`. The whole
`AchieveAi.LmDotnetTools.*` family, including Sandbox, shares this version.
The direct references use exact NuGet versions; restore fails instead of
silently selecting another release. No sibling source build is needed.
The authoritative pins are in `src/Server/Directory.Build.props`.

This release includes SQLite schema v7. Validate upgrades on a disposable
database copy first. Older binaries cannot open the upgraded schema; rolling
back requires restoring a pre-upgrade backup.

## Changing the direct Anthropic model

The `anthropic` provider reads `ANTHROPIC_MODEL` and `ANTHROPIC_BASE_URL`. After these settings change in a reloadable configuration source, the next message in an idle conversation uses the new model and endpoint when its runtime supports live reconfiguration. A saved reasoning effort applies when the new model supports it. Settings supplied through process environment variables take effect when AWB restarts.

If a turn is running during a reload, wait for it to finish and resend. Start a new conversation if the current one has capability tiers or an active remote plugin tool binding. Those bindings are created for a fresh conversation. Its first request uses the new route.

## Architecture decisions

See [`docs/adr/README.md`](docs/adr/README.md) for the index. Notable ADRs:

- [ADR-0001](docs/adr/ADR-0001-architecture-overview.md) — Architecture overview (Orleans + ASP.NET Core + WebSocket + NScript)
- [ADR-0002](docs/adr/ADR-0002-nscript-via-nuget.md) — NScript consumed via NuGet (not project ref or submodule)
- [ADR-0003](docs/adr/ADR-0003-lmdotnettools-via-nuget.md) — LmDotnetTools consumed via NuGet
- [ADR-0004](docs/adr/ADR-0004-razor-templates-for-client-ui.md) — Razor templates for client UI
- [ADR-0005](docs/adr/ADR-0005-localhost-co-host-with-separate-di.md) — LocalHost co-hosts Web + Orleans with separate IHosts
- [ADR-0006](docs/adr/ADR-0006-host-config-layout.md) — Host configuration layout (self-contained hosts, LocalHost composes via renamed links)
- [ADR-0007](docs/adr/ADR-0007-static-content-shared-across-hosts.md) — Static content shared across hosts (neutral tree composed into each host's `wwwroot`)
- [ADR-0008](docs/adr/ADR-0008-serilog-host-only-logging.md) — Serilog in hosts only; structured JSONL on disk; library code uses `ILogger<T>`
- [ADR-0009](docs/adr/ADR-0009-symmetric-rpc-over-websocket.md) — Symmetric WebSocket RPC with grain-routed server-initiated calls

## License

MIT.

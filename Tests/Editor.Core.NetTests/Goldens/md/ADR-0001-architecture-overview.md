# ADR-0001: Architecture overview

- **Status:** Accepted
- **Date:** 2026-05-12
- **Deciders:** repo owner
- **Tags:** architecture, foundational

## Context

AgentWorkBench is a multi-agent orchestration workbench. It needs to host long-lived stateful agents, expose them to remote clients, and support both compiled C# behavior and on-the-fly scripted behavior. The first ADR establishes the top-level shape so subsequent decisions have a frame to fit into.

Forces:

- Agents are stateful, identifiable, and may run for long periods — single-process in-memory orchestration won't scale and is fragile across restarts.
- Clients are interactive — they want low-latency bidirectional communication, not request/response polling.
- We want to author parts of an agent (rules, transforms, prompt assembly) without recompiling the whole server. NScript gives us C#-syntax scripting that's already in the team's toolbox.
- We want first-class access to LLM providers without rebuilding adapters. LmDotnetTools already covers Anthropic / OpenAI / etc.
- The repo owner uses Microsoft Orleans elsewhere and is comfortable with the actor model.

## Decision

We will build AgentWorkBench as:

1. **Server** — an Orleans silo co-hosted in an ASP.NET Core process. Each agent is an Orleans grain identified by a stable key. Persistence is via Orleans grain storage providers (in-memory for dev, to-be-decided for prod).
2. **Transport** — clients connect over **WebSocket** for bidirectional streaming. ASP.NET Core hosts the WS endpoint; the WS layer adapts inbound frames to grain calls and forwards grain-originated events back out.
3. **Scripting** — agent logic that benefits from hot-reload or end-user authoring is expressed in **NScript**. Compiled agent code lives in regular C# projects.
4. **LLM access** — all model calls go through **LmDotnetTools** abstractions; no provider SDK is taken as a direct dependency by agent code.
5. **Client** — initially a console / library client that speaks the same WS contract; UI clients (if any) follow later.
6. **Contracts** — grain interfaces and WS message shapes live in a `Shared` project consumed by both server and client.

This ADR does not pin specific Orleans hosting/clustering choices, storage providers, or auth — those get their own ADRs once we have a use case driving the decision.

## Alternatives considered

- **Plain ASP.NET Core without Orleans.** Simpler initially, but we'd have to roll our own actor identity, single-threaded-per-agent reentrancy, and lifecycle management. Orleans gives those for free.
- **SignalR instead of raw WebSocket.** SignalR is convenient but adds a protocol layer and assumptions (hubs, groups) that may not map cleanly onto grain semantics. We start with raw WS and can add SignalR later if the ergonomics win out.
- **gRPC bidi streaming.** Strong typing is attractive, but browser support is weaker and we don't yet need cross-language clients. Revisit if non-.NET clients become a requirement.
- **Embed Roslyn scripting directly instead of NScript.** Roslyn scripting works but lacks the NScript pipeline (transpilation, source maps, plugin model) that the team already understands.

## Consequences

- **Positive:** clear separation of concerns; Orleans handles concurrency-per-agent; transport and scripting are independently swappable.
- **Negative:** Orleans adds operational complexity (silo lifecycle, clustering config) that a simpler app wouldn't need. WebSocket framing/codec is on us to design — see future ADR.
- **Follow-ups:**
  - ADR for WS message envelope / framing.
  - ADR for grain storage provider choice.
  - ADR for auth / identity on the WS endpoint.
  - ADR for how NScript scripts are loaded, sandboxed, and invoked from grains.

## References

- [Microsoft Orleans documentation](https://learn.microsoft.com/dotnet/orleans/)
- [NScript](https://github.com/achieveai/NScript)
- [LmDotnetTools](https://github.com/achieveai/LmDotnetTools)

# ADR-0008: One Core source for NScript and .NET, NScript pinned exactly

- **Status:** Accepted
- **Date:** 2026-12-01 (Core on .NET); NScript 1.1.25 in AWB PR #252
- **Deciders:** Gautam
- **Tags:** build, nscript

## Context

The browser editor, the authority on the server and the LLM seats must use the same model and rebase code, or they drift.
The LLM seat runs beside the authority with no browser, so Core must also compile for .NET. It also gives fast tests
without a browser.

## Decision

- `Editor.Core` has no DOM and no UI types, and is compiled twice: by Cs2Jsc (NScript) into the page bundle, and as
  `Editor.Core.Net` from **the same source files** for the server.
- **Core's C# is restricted** to what both compilers accept: no case calls (`SpecTable.Lower` instead of `ToLower`),
  ordinal compares and searches only, no `yield`, no generic `Dictionary<K,V>` (flow and spec maps sit behind a small
  type with an NScript body and a .NET body), positions are immutable classes. Open NScript bugs are worked around, then
  filed upstream; workarounds go when the fix ships (PR #252 removed those fixed in 1.1.23-1.1.25).
- **NScript pins are exact and agree:** Cs2Jsc, the SDK, the framework, SunlightUnit and SunlightTestAdapter are one
  version, in the editor's three files (`Directory.Build.props`, `global.json`, `.config/dotnet-tools.json`) and the
  packages' dependencies are exact (`[1.1.25]`).
- Core, Control and Core.Net share **one version** (`EditorVersion`): the browser and the server must run the same Core.

## Alternatives considered

- **Core on .NET only, LLM seats in the owner's tab.** The fallback in the plan; the LLM could then edit only while that
  tab is open, and the server would hold no document.
- **Port the logic twice.** Drifts.

## Consequences

- **Positive:** one rebase implementation; scripted facts and fuzz run on .NET in seconds (`Editor.Core.NetTests`).
- **Negative:** a Core edit that does not compile for NScript breaks every host build; the restricted C# subset.

## References

- [Architecture plan](../plans/2026-12-01-wysiwyg-editor-architecture.md) section 15.
- AWB PR achieveai/AgentWorkBench#252; NScript issues achieveai/NScript#164-#176.

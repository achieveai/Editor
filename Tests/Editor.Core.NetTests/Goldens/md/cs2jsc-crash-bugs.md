# Cs2Jsc 1.1.x — patterns the C# compiler accepts that NScript handles incorrectly

## Versions verified

| Version | Bug #1 (cross-assembly internal) | Bug #2 (`Dictionary x; try { x = JSON.Parse(s); }`) |
|---|---|---|
| 1.1.1 (original repro) | compiler crash — `NotSupportedException` in `SymbolSerializer.Serialize(TypeSymbol)` | compiler crash, same stack |
| 1.1.5 (re-tested 2026-05-21) | still compiler crash, identical stack | still compiler crash, identical stack |
| 1.1.6 (re-tested 2026-05-21) | improved: clean `CS0117` — member invisible despite `[InternalsVisibleTo]` | improved: clean `CS0305` — Dictionary ambiguous resolution in some files |
| **1.1.7** (re-tested 2026-05-21) | **unchanged from 1.1.6 — still `CS0117`** | **unchanged from 1.1.6 — still `CS0305` at same line** |
| **1.1.8** (2026-05-31) | unchanged — `public` workaround stays | unchanged. **NEW:** the bug #2 family resurfaced as a hard *compiler crash* (not a diagnostic) on a `[Script]`-extern in upstream's own framework code — see **Bug #3** below |
| **1.1.20** (2026-11-08) | **works** with a declared `[InternalsVisibleTo]` (checked on 1.1.20): an `internal` call compiles and runs. NScript #93 fixed the crash on binding errors | **not an NScript bug**: the untyped `Dictionary` is in `System.Collections`, and `WebSocketLogSink.cs` did not import it. With `using System.Collections;` the idiom compiles and runs |
| **1.1.21** (2026-11-09) | still works; Views now grants `[InternalsVisibleTo]` to the unit tests too (`ClientBoot.InstallLogSinks`) | unchanged. Creating a generic `Dictionary<K,V>` is now a compile error (#156) instead of a run-time throw |

> **1.1.21 (NScript #152-#158).** Fixed and pinned by `NScriptFixed1121GuardTests`: `[Conditional]`
> calls dropped (#152), a call to an unimplemented `partial` method dropped instead of crashing (#153),
> `JSON.stringify` writes a boxed value as the value (#154; `postMessage` clones and `typeof` still
> see the box), `-=` on an empty event is a no-op (#155), and a space beside an inline binding is
> kept (#157), outside `@foreach` loops only. 1.1.22 (NScript #161) keeps it inside loops and `@if`
> too; `NScriptFixed1122GuardTests` pins it.
> #158 added pointer capture and a `URL` constructor, which let AWB port `awb-mini-apps.js`,
> `awb-panel-grid.js` and `awb-panel-splitters.js` to C#.

> **Operational note (2026-05-21):** Per repo-owner decision, we have stopped retrying the `[InternalsVisibleTo]` revert on every NScript bump — Bug #1 has now persisted across 1.1.1 → 1.1.8, and re-checking it consumes ~5 minutes per bump for no signal. The next person who bumps NScript should keep the `public` workaround in place and only re-test if the NScript release notes explicitly mention cross-assembly `internal` / `[InternalsVisibleTo]` work. Same applies to Bug #2 unless the release notes mention name-resolution or `Dictionary` changes.

**Summary:** 1.1.6 turned both compiler crashes into clean Roslyn diagnostics. 1.1.7 made no further progress on these two bugs — same error codes, same source locations, same workarounds required. The underlying behavior is still wrong (cross-assembly internal access doesn't see the member; `Dictionary` resolves to the generic when it shouldn't in some binding contexts), so the workarounds described below still apply.

The 255-test AgentWorkBench suite (242 prior + 13 new NScript unit tests added against the SunlightTestAdapter harness) passes on 1.1.5, 1.1.6, and 1.1.7 once the workarounds are kept in place.

## Environment

| | |
|---|---|
| **Cs2Jsc tool** | 1.1.8 (host) — bugs #1/#2 first reproduced on 1.1.1; bug #3 new in 1.1.8 |
| **NScript SDK** | 1.1.8 |
| **Sunlight.Framework + SunlightUnit + SunlightTestAdapter** | 1.1.8 |
| **mscorlib (Mcqdb.NScript.MsCorlib)** | 1.1.8 |
| **Target** | netstandard2.1, C# 8.0 |
| **.NET SDK** | 9.0.308 |
| **Repo where reproduced** | AgentWorkBench at `B:\sources\AgentWorkBench\` |

Both crashes manifest as `System.NotSupportedException: Specified method is not supported.` at `NScript.Csc.Lib.SymbolSerializer.Serialize(TypeSymbol type)`, which appears to be an `AddTypeSpecId` path that the symbol serializer reaches when emitting the bound AST for a single method body.

The crashes are reproducible deterministically; both are blocking enough that a workaround had to ship in production code (see "Workarounds" at the bottom).

---

## Bug #1 — Cross-assembly `internal` member access crashes the AST serializer

> **Fixed** (NScript #93; checked on 1.1.20 with a probe). `WebSocketLogSink.BuildEnvelope`
> is `internal` again, and ApiServices grants `[InternalsVisibleTo]` to the unit tests.
> The section below is kept as history.

### Summary

Calling an `internal static` method (or referencing an `internal` type) on a class defined in another NScript-built assembly — even when `[assembly: InternalsVisibleTo("ConsumerAssembly")]` is correctly declared on the producer — crashes Cs2Jsc instead of either compiling normally or producing the standard `CS0122` "inaccessible due to its protection level" diagnostic.

### Minimal repro

**Producer assembly** (`Producer.csproj`, `Sdk="Mcqdb.NScript.Sdk"`):

```xml
<ItemGroup>
  <InternalsVisibleTo Include="Consumer" />
</ItemGroup>
```

```csharp
namespace Producer
{
    public sealed class Thing
    {
        internal static string Hello() { return "hi"; }
    }
}
```

**Consumer assembly** (`Consumer.csproj`, `Sdk="Mcqdb.NScript.Sdk"`, project-references `Producer.csproj`):

```csharp
namespace Consumer
{
    public static class Caller
    {
        public static void Go()
        {
            var s = Producer.Thing.Hello();  // crashes Cs2Jsc here
        }
    }
}
```

`dotnet build Consumer.csproj` crashes the compiler.

### Expected

Either:
- **Success**: `internal` member is visible via `[InternalsVisibleTo]`, generated JS calls it like any public member.
- **Failure with diagnostic**: if NScript intentionally doesn't support cross-assembly `internal`, emit `CS0122` (or a custom error) so the user sees a clear "make this `public`" message instead of a compiler crash.

### Actual

`Process terminated. System.NotSupportedException: Specified method is not supported.`

### Stack trace (abridged)

```
at NScript.Csc.Lib.SymbolSerializer.Serialize(TypeSymbol type)
at NScript.Csc.Lib.SymbolSerializer.AddTypeSpecId(TypeSymbol type)
at NScript.Csc.Lib.SymbolSerializer.GetTypeSpecId(TypeSymbol type)
at NScript.Csc.Lib.BoundAstToAstBase.GetLocalVariable(LocalSymbol localSymbol, SerializationContext arg)
at NScript.Csc.Lib.BoundAstToAstBase.VisitLocalDeclaration(BoundLocalDeclaration node, SerializationContext arg)
at Microsoft.CodeAnalysis.CSharp.BoundTreeVisitor`2.Visit(BoundNode node, A arg)
at NScript.Csc.Lib.BoundAstToAstBase.VisitToStatement(BoundNode node, SerializationContext arg)
at NScript.Csc.Lib.BoundAstToAstBase.Visit(BoundBlock node, SerializationContext arg, MethodSymbol methodSymbol, BoundStatementList parentBlockWithInitializers)
at NScript.Csc.Lib.BoundAstToAstBase.GetParameterBlock(MethodSymbol methodSymbol, BoundNode boundNode, BoundStatementList initializers, SerializationContext arg)
at NScript.Csc.Lib.BoundAstToAstBase.GetMethodBody(MethodSymbol methodSymbol, BoundNode boundNode, BoundStatementList initializers, SerializationContext arg)
at NScript.Csc.Lib.SerializationHelper.<>c__DisplayClass1_0.<InjectIntoCompilation>b__0(...)
at Microsoft.CodeAnalysis.CSharp.MethodCompiler.CompileMethod(...)
at Microsoft.CodeAnalysis.CSharp.MethodCompiler.CompileNamedType(NamedTypeSymbol containingType)
```

### Where I hit this in practice

Setting up `AgentWorkBench.Client.UnitTests` (an NScript test library using `Mcqdb.NScript.SunlightTestAdapter`) to call `internal static WebSocketLogSink.BuildEnvelope(List<LogEvent>, int)` from `AgentWorkBench.Client.ApiServices`. Standard `[InternalsVisibleTo("AgentWorkBench.Client.UnitTests")]` declaration on the producer, project reference on the consumer.

### 1.1.6 status

The compiler no longer crashes. It now emits:

```
error CS0117: 'WebSocketLogSink' does not contain a definition for 'BuildEnvelope'
```

— i.e., from the consumer's perspective the internal member is invisible despite `[InternalsVisibleTo]`. Same effective bug (cross-assembly internal access doesn't work between two NScript projects) but the diagnostic is friendly. CS0117 vs CS0122 is notable: the member appears not to exist *at all* in the consumer's symbol table, rather than existing-but-inaccessible. That's a hint at where the fix needs to land — assembly metadata import probably skips internal members of NScript-built assemblies regardless of `[InternalsVisibleTo]`.

### Hypothesis about root cause

`SymbolSerializer.Serialize(TypeSymbol)` likely has a switch over `TypeKind` / `SymbolKind` whose default arm throws `NotSupportedException`. Cross-assembly `internal` resolution may surface a `TypeSymbol` variant the switch doesn't enumerate (perhaps a `Retargeting*Symbol` flavor — Roslyn uses retargeting symbols for cross-compilation symbol references and these are distinct from same-assembly source symbols).

### Workaround

Promote the member to `public`. In production NScript code this is usually fine because the JS output is already client-visible (no real privacy gained from `internal`). Per `WebSocketLogSink.BuildEnvelope` in the repo, the workaround is just:

```diff
- internal static string BuildEnvelope(List<LogEvent> events, int dropped)
+ public static string BuildEnvelope(List<LogEvent> events, int dropped)
```

### Why this matters

Cross-assembly `internal` with `[InternalsVisibleTo]` is the idiomatic way to expose unit-test seams on production types without polluting the public API. Without it, every testable detail has to be `public` or the test has to use reflection. The crash (vs a clean diagnostic) is also surprising: hours of bisection to find a one-character protection level change.

---

## Bug #2 — `T x; try { x = JSON.Parse(s); } catch { … }` crashes on second occurrence in same file

> **Resolved on 1.1.20: not an NScript bug.** The `CS0305` form is correct C#: the untyped
> `Dictionary` is `System.Collections.Dictionary`, and `WebSocketLogSink.cs` imports only
> `System.Collections.Generic`, so `Dictionary` names the generic type. `RpcConnection.cs`
> imports `System.Collections`, which is why the same idiom works there. Probe on 1.1.20: with
> `using System.Collections;` added, `Dictionary x; try { x = JSON.Parse(s); } catch { … }`
> compiles and runs. The 1.1.1 crash form is history.

### Summary

The idiom

```csharp
Dictionary x;
try { x = JSON.Parse(s); }
catch { return; }
// use x
```

works in `RpcConnection.OnWsMessage` (`src/Client/Services/ApiServices/Rpc/RpcConnection.cs:163-168`) but the *exact same pattern* in `WebSocketLogSink.SendPayload` (same project, same usings, same target framework) crashes Cs2Jsc with the identical `SymbolSerializer.Serialize(TypeSymbol)` exception. Removing the try/catch (or inlining the call into a `try { var x = JSON.Parse(s); rpc.Notify(…, x); } catch { }` block) makes it compile.

The crash is binding-order sensitive — replacing the `Dictionary` local with `var argsObj = JSON.Parse(payload)` and putting the `Notify` call inside the same `try` works.

### Minimal repro (file A — works)

```csharp
namespace Repro {
    using System.Web;
    public sealed class A {
        public void Do(string text) {
            Dictionary dict;
            try { dict = JSON.Parse(text); }
            catch { return; }
            // ... use dict ...
        }
    }
}
```

### Minimal repro (file B — crashes Cs2Jsc 1.1.1)

```csharp
namespace Repro {
    using System.Web;
    public sealed class B {
        private readonly object _whatever;
        public B(object x) { _whatever = x; }

        public void Send(string payload) {
            Dictionary argsObj;
            try { argsObj = JSON.Parse(payload); }
            catch { return; }
            DoSomething(argsObj);
        }

        private static void DoSomething(object o) { }
    }
}
```

(In the AgentWorkBench repro, file A is `RpcConnection.cs`, file B is `WebSocketLogSink.cs`. The two files differ in unrelated ways: number of fields, presence of a constructor with parameters, etc. I have not yet isolated the *specific* trigger but suspect a binding-order interaction with NScript's per-class type-spec table.)

### Expected

The two files should compile identically — they use the same standard library API the same way.

### Actual

`Process terminated. System.NotSupportedException: Specified method is not supported.`

### Stack trace (abridged) — identical to bug #1

```
at NScript.Csc.Lib.SymbolSerializer.Serialize(TypeSymbol type)
at NScript.Csc.Lib.BoundAstToAstBase.GetLocalVariable(LocalSymbol localSymbol, SerializationContext arg)
at NScript.Csc.Lib.BoundAstToAstBase.VisitLocalDeclaration(BoundLocalDeclaration node, SerializationContext arg)
…
```

### 1.1.6 status

The compiler no longer crashes. It now emits:

```
error CS0305: Using the generic type 'Dictionary<K, V>' requires 2 type arguments
```

— i.e., in `WebSocketLogSink.cs` the bare `Dictionary` resolves to `System.Collections.Generic.Dictionary<K, V>` instead of the `System.Web.Dictionary` JS-object wrapper, even though both `using System.Collections.Generic;` and `using System.Web;` are present. In `RpcConnection.cs` (same project, same namespace, same `using System.Web;`) the same bare name resolves correctly to `System.Web.Dictionary`. The difference: `RpcConnection.cs` also has `using System.Collections;` (which doesn't contain a `Dictionary` type but apparently shifts NScript's resolver). This strongly suggests the bug is in NScript's name-resolution / using-directive priority pass — the C# spec says it should be deterministic based on enclosing context, not based on which other namespaces happen to be imported.

`System.Web.Dictionary` is fully qualifiable in 1.1.5 (e.g. `System.Web.Dictionary x;`) but in 1.1.6 that produces `CS0234: The type or namespace name 'Dictionary' does not exist in the namespace 'System.Web'`, suggesting the type was renamed or moved between the two versions. We did not investigate the framework change further — the inlined-try workaround sidesteps the type-naming entirely.

### Workaround (used in production)

Inline the `JSON.Parse` and the consumer call inside a single `try`, so no `T x;`-then-assign-in-try local declaration is needed:

```csharp
private void SendPayload(string payload)
{
    try
    {
        var argsObj = JSON.Parse(payload);
        this._rpc.Notify("Diagnostics.LogBatch", argsObj);
    }
    catch { /* fire-and-forget */ }
}
```

The trade-off: if `Notify` itself throws (it shouldn't, but bugs happen), the catch will silently swallow that too. Acceptable for a fire-and-forget log sink.

### Why this matters

Same severity as bug #1 — the failure mode is a compiler crash, not a diagnostic. Without prior knowledge of the workaround, the natural debugging path is to assume the test code is wrong (it isn't) or that NScript can't handle `Dictionary` locals (it can — see RpcConnection). Hours of bisection.

---

## Bug #3 — `[Script]`-extern with `JSON.parse(...)` inside `try/catch` crashes Cs2Jsc 1.1.8

> **Fixed in 1.1.18** (NScript #136: the `[Script]` parser takes `try/catch`).
> The test bundle calls `LogSinkFactory.CreateFromBootstrap` again, and the
> probe `NScriptFixedBugGuardTests.ScriptBodyStatements` pins the fix. The
> section below is kept as history.

Discovered 2026-05-31 while wiring AgentWorkBench's NScript client tests to
the new `LogSinkFactory.CreateFromBootstrap` (NScript 1.1.8 WI-99). This is
the **bug #2 family** (JSON-parse-inside-try) but in a different surface —
a `[Script(...)]`-attributed `extern` method whose raw-JS body parses inside
a `try/catch` — and it manifests as a **hard compiler crash**, not the clean
`CS0305` diagnostic 1.1.6/1.1.7 produced for the C#-level form.

### Where it bites

`Sunlight.Framework.WindowWebSocketTransport.ParseAckIds`
(`Sources/Framework/Sunlight.Framework/Logging/WindowWebSocketTransport.cs`)
ships in the 1.1.8 framework package. Its body is a `[Script]` extern whose
JS does `@:JSON.parse(data)` inside a `try { … } catch (e) { … }`. Any
downstream NScript bundle that references a code path reaching
`ParseAckIds` — e.g. `LogSinkFactory.CreateFromBootstrap`, which constructs
a `WindowWebSocketTransport` — fails to compile.

### Actual

```
NScript.Exe : error UNK0001: Error hit when parsing function
System.String[] Sunlight.Framework.WindowWebSocketTransport::ParseAckIds(System.Object)
```

(The compile aborts with a non-zero exit; the `nscript.cmd` MSBuild step
reports `MSB3073 … exited with code -1`.)

### Impact + workaround (until 1.1.18)

The upstream WS / Failover client sinks were unusable from a downstream
bundle in 1.1.8 because `LogSinkFactory` transitively reaches the poisoned
method. AgentWorkBench's test-bundle bootstrap therefore wired
`HttpLogSink` **directly** instead of going through `LogSinkFactory` — same
JSONL output to the SunlightTestAdapter ingest endpoint, no WS/ACK path.
`src/Client/Tests/AgentWorkBench.Client.UnitTests/BundleBootstrap.cs` uses
the factory again since the 1.1.20 bump.

### Note: a separate (non-Cs2Jsc) SunlightTestAdapter packaging gap

Also found in 1.1.8 and worth filing alongside, though it's a packaging
bug not a compiler bug: the `Mcqdb.NScript.SunlightTestAdapter` package
*bundles* Serilog + `Sunlight.Logging.Server` DLLs under `build/net8.0/`
but its consumer `.targets` only copies `Sunlight.TestAdapter.dll` to the
consumer bin. When a consumer sets `<LogEndpoint>`, the executor JITs the
Serilog-backed `IngestHost` and the CLR throws
`Could not load file or assembly 'Serilog, Version=2.0.0.0'`. Workaround:
an MSBuild target in the runner csproj copies the bundled DLLs from the
restored package (`$(PkgMcqdb_NScript_SunlightTestAdapter)\build\net8.0\`)
into the runner output. Full write-up in
`scratchpad/conversation_memories/nscript-1-1-8-consumption/serilog-load-failure-rootcause.md`.

## Suggested fix scope (for NScript maintainers)

Originally targeted at `NScript.Csc.Lib.SymbolSerializer.Serialize(TypeSymbol)` — that's where 1.1.1/1.1.5 crashed. **1.1.6 appears to have already done step 2** (promote the NotSupportedException into a Roslyn Diagnostic): both bugs now surface as compile errors instead of process termination, which is a huge usability win.

Remaining work for full fixes:

- **Bug #1**: assembly-metadata import should expose `internal` members of NScript-built assemblies to consumers listed in `[InternalsVisibleTo]`. Right now the metadata reader appears to filter internal members unconditionally when crossing NScript assembly boundaries — symptom is `CS0117` ("does not contain a definition") rather than the expected `CS0122` ("inaccessible due to its protection level"). The filter is too aggressive.
- **Bug #2**: name resolution should pick `System.Web.Dictionary` over `System.Collections.Generic.Dictionary<K,V>` consistently when both are in scope via `using` directives. Today the choice depends on which *other* unrelated namespaces are also imported (`using System.Collections;` flips the result), which violates C# resolution determinism.

### Repro priority

Bug #1 (cross-assembly internal) is higher priority — it's a well-defined, idiomatic .NET pattern that breaks. Bug #2 is rarer but more bewildering when it hits because identical-looking code works in a sibling file.

---

## References (in AgentWorkBench repo)

- `src/Client/Services/ApiServices/Rpc/WebSocketLogSink.cs` — `BuildEnvelope` is `internal`; ApiServices grants `[InternalsVisibleTo]` to the unit tests in `ApiServices/AssemblyInfo.cs`. `SendPayload` parses and notifies inside one `try` (fire-and-forget).
- `CLAUDE.md` §"NScript pitfalls" — workaround discipline documented for the team.
- `src/Client/Tests/AgentWorkBench.Client.UnitTests/` — first NScript test project that hit bug #1 during bring-up.

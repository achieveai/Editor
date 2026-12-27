# Editor

A co-edited WYSIWYG editor for [NScript](https://github.com/achieveai/NScript) pages. The files are plain Markdown (or
HTML for a paste or a copy). Many seats edit one document; an authority (in the browser or on a .NET server) orders their
operations, and every seat rebases on it.

This folder builds, tests and packs on its own: its `Directory.Build.props/.targets`, `global.json` and `NuGet.config`
import nothing from above it.

## Projects

| Project | What | Package |
|---|---|---|
| `Editor.Core` | Model, operations, rebase, Markdown and HTML formats. No DOM. NScript. | `AchieveAi.Editor.Core` |
| `Editor.Control` | The editor in the page: view, input, toolbar, table tools; `wwwroot/` web files. NScript. | `AchieveAi.Editor.Control` |
| `Editor.Core.Net` | `Editor.Core`'s own sources built for .NET, for a server that holds the document. | `AchieveAi.Editor.Core.Net` |
| `Editor.Demo` | Dev pages: `/editor-demo.html` (two seats and an authority) and `/editor-playground.html`. | none |
| `Editor.Demo.Host` | A small web host that serves those pages (loopback only): `dotnet run --project Editor.Demo.Host` (port 5080, `--port`). | none |
| `Tests/Editor.Core.NetTests` | Core on .NET: scripted facts, goldens, fuzz laws (`EDITOR_FUZZ_SEEDS=3000` for a long run). | none |
| `Tests/Editor.UnitTests(.Runner)` | Browser tests in headless Chromium (SunlightTestAdapter). | none |
| `Tests/Editor.E2ETests` | Real-key tests (Playwright) against the demo host, in process: caret, Tab, menus, tables. | none |

All three packages carry one version (`EditorVersion` in `Directory.Build.props`): the browser and the server must run
the same Core.

## Build, test, pack

```powershell
dotnet tool restore   # Cs2Jsc, the NScript compiler the SDK runs
dotnet build Editor.sln
dotnet test Tests\Editor.Core.NetTests\Editor.Core.NetTests.csproj
dotnet test Tests\Editor.UnitTests.Runner\Editor.UnitTests.Runner.csproj
dotnet pack Editor.sln -c Release -o out
```

The browser tests install Playwright's Chromium on their first run.

`pwsh scripts/ci.ps1` (it also gates `Model/` and `Ops/` naming no property key: `scripts/line-counts.ps1`) runs all of the above the way CI does and checks what it made (the NScript pins agree, each test
run executed tests and skipped none, the packages hold their files and depend on the exact pinned NScript packages).
CI runs it on every push (`.github/workflows/ci.yml`, GitHub's Windows runners) and keeps the packages for 7 days; nothing
is published.

## NScript version

`Editor.Core` and `Editor.Control` ship as DLLs. A host's NScript compiler reads the syntax tree each DLL carries, in a
format only the same NScript version reads. So a host must build with exactly the NScript version in
`Directory.Build.props` (`NScriptPackagesVersion`), `global.json` (`Mcqdb.NScript.Sdk`) and
`.config/dotnet-tools.json` (`Mcqdb.NScript.Cs2Jsc`, the compiler the SDK runs as a local tool). Bump all three
together, and publish new editor packages before the host moves.

## Host page

A host serves two folders (`Editor.Assets.props`, or `EditorStaticAssetsDir` from the `AchieveAi.Editor.Control`
package's build file) into its web root, keeping their paths:

- `EditorStaticAssetsDir`: `css/editor.css` (the default look: the document is the element the editor mounts on,
  class `ed-doc`) and `js/awb-math.js` (Word's linear math format; `awb-math/` builds it).
- `EditorDemoAssetsDir`: the dev pages and `js/Editor.Demo.*`. Development only: never publish it.

The page itself loads what the editor does not ship, in the same `js/` folder as `awb-math.js`:

- `js/purify.min.js` and `js/awb-richtext.js` (`window.awbRichText`): KaTeX, for equations. `awb-math.js` loads from
  the folder that serves `awb-richtext.js`, the first time an equation opens.
- `js/smiles-drawer-2.4.1.mjs` set as `window.awbSmiles`, then an `awb-smiles-ready` event: molecules (SMILES).

Without them, equations and molecules are not drawn.

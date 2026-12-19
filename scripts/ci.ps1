<#
.SYNOPSIS
    Builds, tests and packs the editor the way CI does, then checks what it made. Run it in pwsh, from anywhere.

.DESCRIPTION
    * The editor's NScript pins agree with each other: NScriptPackagesVersion (Directory.Build.props), the SDK
      (global.json) and the Cs2Jsc tool (.config/dotnet-tools.json). A host must build with exactly the NScript version
      that built the DLLs (README.md, "NScript version").
    * dotnet tool restore, dotnet build Editor.sln.
    * Editor.Core.NetTests and the browser tests (Editor.UnitTests.Runner). Exit 0 is not enough: a run that found no
      tests, or skipped them, exits 0 too. Each run writes a TRX file and Get-TrxProblem needs at least one executed
      test, none skipped, none failed.
    * dotnet pack: the three packages hold their files and depend on exactly the pinned NScript packages, the NScript
      DLLs carry their syntax tree, and nothing else was packed. Packages are written to -OutDir and never pushed.

    Exit 0 when every check passes, 1 otherwise.

.EXAMPLE
    ./scripts/ci.ps1
    ./scripts/ci.ps1 -OutDir C:\temp\editor-out
#>
[CmdletBinding()]
param(
    [string] $OutDir = (Join-Path $PSScriptRoot '../artifacts')
)
$ErrorActionPreference = 'Stop'

$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..')).TrimEnd('\', '/')
$OutDir = [IO.Path]::GetFullPath($OutDir)
$problems = [System.Collections.Generic.List[string]]::new()
. (Join-Path $PSScriptRoot 'Test-TrxRan.ps1')
. (Join-Path $PSScriptRoot 'Test-Package.ps1')

if ($root.Contains(' ')) { throw "'$root' has a space; NScript's compiler cannot build there. Use a folder without one." }

# --- NScript pins ----------------------------------------------------------------------------------------------------
function Get-PropsValue([string] $Path, [string] $Name) {
    $match = [regex]::Match([IO.File]::ReadAllText($Path), "<$Name>([^<]+)</$Name>")
    if ($match.Success) { return $match.Groups[1].Value.Trim() }
    return $null
}
$frameworkPin = Get-PropsValue (Join-Path $root 'Directory.Build.props') 'NScriptPackagesVersion'
$sdkPin = (Get-Content -LiteralPath (Join-Path $root 'global.json') -Raw | ConvertFrom-Json).'msbuild-sdks'.'Mcqdb.NScript.Sdk'
$toolPin = (Get-Content -LiteralPath (Join-Path $root '.config/dotnet-tools.json') -Raw | ConvertFrom-Json).tools.'Mcqdb.NScript.Cs2Jsc'.version
if (-not $frameworkPin) { $problems.Add('Directory.Build.props has no NScriptPackagesVersion.') }
if ($sdkPin -ne $frameworkPin) { $problems.Add("global.json pins the SDK at '$sdkPin', NScriptPackagesVersion is '$frameworkPin'.") }
if ($toolPin -ne $frameworkPin) { $problems.Add(".config/dotnet-tools.json pins Cs2Jsc at '$toolPin', NScriptPackagesVersion is '$frameworkPin'.") }
Write-Host "NScript pins: framework $frameworkPin, SDK $sdkPin, Cs2Jsc $toolPin."

# --- Build, test, pack -----------------------------------------------------------------------------------------------
function Invoke-Step([string] $Label, [scriptblock] $Command) {
    Write-Host "== $Label"
    & $Command 2>&1 | ForEach-Object { "   $_" } | Select-Object -Last 40 | Write-Host
    if ($LASTEXITCODE -ne 0) { $problems.Add("$Label failed (exit $LASTEXITCODE).") ; return $false }
    return $true
}

if ($problems.Count -eq 0) {
    if (Test-Path -LiteralPath $OutDir) { Remove-Item -LiteralPath $OutDir -Recurse -Force }
    # NuGet.config lists $env:LOCAL_NUGET_FEED as an optional extra source, but an unset variable is not skipped: NuGet
    # reads the text %LOCAL_NUGET_FEED% as a folder that does not exist (NU1301). Point it at an empty one.
    if (-not $env:LOCAL_NUGET_FEED -or -not (Test-Path -LiteralPath $env:LOCAL_NUGET_FEED)) {
        $env:LOCAL_NUGET_FEED = (New-Item -ItemType Directory -Path (Join-Path $OutDir 'no-local-feed') -Force).FullName
    }
    $packages = Join-Path $OutDir 'packages'
    $results = Join-Path $OutDir 'test-results'
    Push-Location $root
    try {
        $ok = Invoke-Step 'dotnet tool restore' { dotnet tool restore }
        if ($ok) { $ok = Invoke-Step 'dotnet build Editor.sln' { dotnet build Editor.sln -nologo -v:q } }
        # The size gate: Model/ and Ops/ name no property key (the demo bundle must exist: Editor.Sln built it).
        if ($ok) { $ok = Invoke-Step 'scripts/line-counts.ps1' { & (Join-Path $root 'scripts/line-counts.ps1') -RequireBundle } }
        foreach ($suite in @(
                @{ Label = 'Editor.Core.NetTests'; Project = 'Tests/Editor.Core.NetTests/Editor.Core.NetTests.csproj' },
                @{ Label = 'Editor.UnitTests.Runner'; Project = 'Tests/Editor.UnitTests.Runner/Editor.UnitTests.Runner.csproj' },
                @{ Label = 'Editor.E2ETests'; Project = 'Tests/Editor.E2ETests/Editor.E2ETests.csproj'; Setup = 'Tests/Editor.E2ETests/bin/Debug/net9.0/playwright.ps1' })) {
            if (-not $ok) { break }
            if ($suite.Setup -and -not (Invoke-Step "install Chromium for $($suite.Label)" { $env:PLAYWRIGHT_SKIP_BROWSER_GC = '1'; & pwsh -NoProfile -File (Join-Path $root $suite.Setup) install chromium })) { $ok = $false; break }
            $folder = Join-Path $results $suite.Label
            $project = $suite.Project
            if (Invoke-Step "dotnet test $($suite.Label)" { dotnet test $project --no-build -nologo --logger 'trx;LogFileName=results.trx' --results-directory $folder }) {
                $reason = Get-TrxProblem $folder
                if ($reason) { $problems.Add("dotnet test $($suite.Label) $reason.") }
                else { Write-Host "   $($suite.Label): the run counts (tests executed, none skipped or failed)." }
            }
        }
        if ($ok -and (Invoke-Step 'dotnet pack Editor.sln' { dotnet pack Editor.sln -c Release -nologo -v:q -o $packages })) {
            # The NScript framework packages the props reference: Core and Control carry them, Core.Net removes them.
            $framework = @([regex]::Matches([IO.File]::ReadAllText((Join-Path $root 'Directory.Build.props')),
                    '<PackageReference Include="(Mcqdb\.NScript\.[^"]+)"') | ForEach-Object { $_.Groups[1].Value })
            if (-not $framework.Count) { $problems.Add('Directory.Build.props references no Mcqdb.NScript framework package.') }
            Test-Package $packages 'AchieveAi.Editor.Core' @('lib/netstandard2.1/Editor.Core.dll', 'README.md') $frameworkPin $framework
            Test-Package $packages 'AchieveAi.Editor.Control' @('lib/netstandard2.1/Editor.Control.dll', 'README.md',
                'staticassets/css/editor.css', 'staticassets/js/awb-math.js', 'staticassets/js/unicodemathml-1.0.7.LICENSE.txt',
                'build/AchieveAi.Editor.Control.props', 'buildTransitive/AchieveAi.Editor.Control.props') $frameworkPin $framework
            Test-Package $packages 'AchieveAi.Editor.Core.Net' @('lib/net9.0/Editor.Core.Net.dll', 'README.md') $frameworkPin @()
            # The NScript DLLs must carry their syntax tree, or a host's compiler cannot read them.
            foreach ($dll in @('Editor.Core/bin/Release/netstandard2.1/Editor.Core.dll', 'Editor.Control/bin/Release/netstandard2.1/Editor.Control.dll')) {
                $bytes = [IO.File]::ReadAllBytes((Join-Path $root $dll))
                if (-not [Text.Encoding]::ASCII.GetString($bytes).Contains('$$BstInfo$$')) { $problems.Add("$dll carries no `$`$BstInfo`$`$ resource.") }
            }
            $demo = @(Get-ChildItem -LiteralPath $packages -Filter '*.nupkg' | Where-Object { $_.Name -match 'Demo|Tests' })
            if ($demo.Count) { $problems.Add("Packed what must not ship: $($demo.Name -join ', ').") }
        }
    }
    finally { Pop-Location }
}

if ($problems.Count) {
    Write-Host ''
    Write-Host "FAIL: $($problems.Count) problem(s):"
    $problems | ForEach-Object { Write-Host "  - $_" }
    exit 1
}
Write-Host 'The editor builds, passes its tests and packs.'
exit 0

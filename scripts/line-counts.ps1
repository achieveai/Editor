<#
.SYNOPSIS
Prints the editor's line counts per area against the plan's targets, and the demo bundle's size.

.DESCRIPTION
The targets are the estimates of docs/plans/2026-12-01-wysiwyg-editor-architecture.md ("Targets"). An area
over its target is marked, never failed. One thing fails the run (exit 1): Model/ or Ops/ naming a property.
The property keys are read from the rows of Specs/ (the key of each new PropSpec(...)), so a new row is checked
without an edit here. A key counts in a string literal, or through its constant (SpecTable.Bold). Comments are not
code. An identifier that only spells a key (IsBold) is not caught: that stays with review.

.EXAMPLE
./scripts/line-counts.ps1
#>
param(
    # The editor's source folder.
    [string] $Root = (Join-Path $PSScriptRoot '..'),
    # The demo bundle a build writes.
    [string] $Bundle = (Join-Path $PSScriptRoot '../Editor.Demo/wwwroot/js/Editor.Demo.js'),
    # Fail when the bundle is missing. CI runs this after the build, so it must be there.
    [switch] $RequireBundle
)

$ErrorActionPreference = 'Stop'

function Write-Summary([string] $line) {
    if ($env:GITHUB_STEP_SUMMARY) { Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value $line }
}

function Stop-Run([string] $message) {
    Write-Host "line-counts: $message"
    Write-Summary "**Editor line counts failed:** $message"
    exit 1
}

# A line without its // comment. A // inside a string or char literal stays.
function Remove-Comment([string] $line) {
    return [regex]::Replace($line, '''(?:\\.|[^''\\])''|"(?:\\.|[^"\\])*"|//.*$',
        { param($m) if ($m.Value.StartsWith('//')) { '' } else { $m.Value } })
}

# The files come from the root's own DirectoryInfo, so each path starts with exactly its FullName
# (Get-ChildItem can spell the root differently, for example a short 8.3 name written out).
$rootDir = Get-Item -LiteralPath $Root
$sources = @($rootDir.EnumerateFiles('*.cs', [System.IO.SearchOption]::AllDirectories) |
    ForEach-Object { [pscustomobject]@{ Path = $_.FullName.Substring($rootDir.FullName.TrimEnd('\', '/').Length + 1).Replace('\', '/'); File = $_.FullName } } |
    Where-Object { $_.Path -notmatch '(^|/)(bin|obj)/' } |
    ForEach-Object {
        $code = @(Get-Content -LiteralPath $_.File | ForEach-Object { Remove-Comment $_ })
        [pscustomobject]@{ Path = $_.Path; Code = $code; Lines = $code.Count; CodeLines = @($code | Where-Object { $_.Trim() }).Count }
    })

$areas = @(
    @{ Name = 'Model/ + Ops/'; Target = 600; Match = '^Editor\.Core/(Model|Ops)/' },
    @{ Name = 'Surface/'; Target = 300; Match = '^Editor\.Core/Surface/' },
    @{ Name = 'Rest of Core (no Formats/)'; Target = 900; Match = '^Editor\.Core/(?!(Model|Ops|Surface|Formats)/)' },
    @{ Name = 'Editor.Control (no Dom/)'; Target = 1500; Match = '^Editor\.Control/(?!Dom/)' },
    @{ Name = 'Formats/'; Target = 1500; Match = '^Editor\.Core/Formats/' },
    @{ Name = 'Dom/ facades (not counted)'; Target = 0; Match = '^Editor\.Control/Dom/' },
    @{ Name = 'Everything else (demo, tests)'; Target = 0; Match = '^(?!Editor\.(Core|Control)/)' }
)

$format = '{0,-30} {1,5} {2,6} {3,6} {4,7} {5,6}'
Write-Host ($format -f 'Area', 'Files', 'Lines', 'Code', 'Target', 'Over')
Write-Summary '### Editor line counts'
Write-Summary ''
Write-Summary '| Area | Files | Lines | Code | Target | Over |'
Write-Summary '|---|---:|---:|---:|---:|---:|'
foreach ($area in $areas) {
    $files = @($sources | Where-Object { $_.Path -match $area.Match })
    $lines = ($files | Measure-Object -Property Lines -Sum).Sum
    $code = ($files | Measure-Object -Property CodeLines -Sum).Sum
    $target = if ($area.Target) { $area.Target } else { '' }
    $over = if ($area.Target -and $code -gt $area.Target) { '+' + ($code - $area.Target) } else { '' }
    Write-Host ($format -f $area.Name, $files.Count, [int] $lines, [int] $code, $target, $over)
    Write-Summary "| $($area.Name) | $($files.Count) | $([int] $lines) | $([int] $code) | $target | $over |"
}

Write-Host ''
Write-Host 'Lines: every line. Code: without blank lines and // comments. Over: Code lines past the target (an estimate; not a gate).'
Write-Summary ''
Write-Summary 'Lines: every line. Code: without blank lines and `//` comments. Over: Code lines past the target (an estimate; not a gate).'

if (Test-Path -LiteralPath $Bundle) {
    $bytes = (Get-Item -LiteralPath $Bundle).Length
    $bundleLine = 'Bundle {0}: {1:N0} bytes ({2:N1} KiB)' -f (Split-Path -Leaf $Bundle), $bytes, ($bytes / 1024)
    Write-Host $bundleLine
    Write-Summary ''
    Write-Summary $bundleLine
}
elseif ($RequireBundle) { Stop-Run "the bundle $Bundle is missing. Build the solution first." }
else { Write-Host "Bundle $(Split-Path -Leaf $Bundle): not built." }

# The gate. The keys are the first argument of each property row (new PropSpec(...)) in Specs/: a quoted key or a
# string constant of a Specs/ type, named by its file's type. Other quoted words there (a list value, an alphabet, a
# link scheme) are not keys.
$values = @{}
$rowKeys = @()
foreach ($spec in @($sources | Where-Object { $_.Path -match '^Editor\.Core/Specs/' })) {
    $text = $spec.Code -join "`n"
    $type = [System.IO.Path]::GetFileNameWithoutExtension($spec.Path)
    foreach ($m in [regex]::Matches($text, 'const\s+string\s+(\w+)\s*=\s*"([^"\\]*)"')) {
        $values[$m.Groups[1].Value] = [pscustomobject]@{ Type = $type; Value = $m.Groups[2].Value }
    }
    $rowKeys += @([regex]::Matches($text, 'new\s+PropSpec\s*\(\s*("[^"\\]*"|[\w.\s]+?)\s*,') | ForEach-Object { $_.Groups[1].Value })
}

$keys = @()
$constants = @()
foreach ($rowKey in $rowKeys) {
    if ($rowKey.StartsWith('"')) { $keys += $rowKey.Trim('"'); continue }
    $name = ($rowKey -split '\.')[-1].Trim()
    if (-not $values.ContainsKey($name)) { Stop-Run "the property row key $rowKey is neither a quoted key nor a string constant of Specs/." }
    $keys += $values[$name].Value
    $constants += '\b' + $values[$name].Type + '\s*\.\s*' + $name + '\b'
}

$keys = @($keys | Sort-Object -Unique)
$guarded = @($sources | Where-Object { $_.Path -match '^Editor\.Core/(Model|Ops)/' })
if ($keys.Count -eq 0) { Stop-Run 'no property row (new PropSpec) found in Editor.Core/Specs. The check would pass anything.' }
if ($guarded.Count -eq 0) { Stop-Run 'no source found in Editor.Core/Model or Editor.Core/Ops. The check would pass anything.' }

$named = @()
foreach ($source in $guarded) {
    for ($i = 0; $i -lt $source.Code.Count; $i++) {
        $line = $source.Code[$i]
        $hits = @([regex]::Matches($line, '"((?:\\.|[^"\\])*)"') | ForEach-Object { $_.Groups[1].Value } | Where-Object {
                $literal = $_
                @($keys | Where-Object { $literal -ceq $_ -or $literal -ceq $_.TrimEnd(':') -or ($_.EndsWith(':') -and $literal.StartsWith($_)) }).Count -gt 0
            } | ForEach-Object { '"' + $_ + '"' })
        $hits += @($constants | ForEach-Object { [regex]::Matches($line, $_) } | ForEach-Object { $_.Value })
        foreach ($hit in $hits) { $named += "$($source.Path):$($i + 1): $hit" }
    }
}

Write-Host "Property keys from Specs/: $($keys -join ', '). Checked $($guarded.Count) files in Model/ and Ops/."
if ($named.Count -gt 0) {
    Stop-Run "Model/ or Ops/ names a property in $($named.Count) place(s): $($named -join '; '). They must ask the spec table."
}

Write-Summary ''
Write-Summary "Model/ and Ops/ name no property (keys from Specs/: $($keys -join ', '))."
exit 0

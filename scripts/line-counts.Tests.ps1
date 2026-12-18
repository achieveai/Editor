# Checks of scripts/line-counts.ps1's one gate (Model/ and Ops/ name no property), on a copy of the real Specs/
# and one probe file in Model/. Needs no build. Works in Windows PowerShell 5.1 and pwsh.
$ErrorActionPreference = 'Stop'

$script = Join-Path $PSScriptRoot 'line-counts.ps1'
$specs = Join-Path $PSScriptRoot '../Editor.Core/Specs'
$fixtureRoot = Join-Path ([IO.Path]::GetTempPath()) ('editor-line-counts-tests-' + [Guid]::NewGuid().ToString('N'))

function Assert-Gate([string] $Scenario, [string] $Body, [int] $ExpectExit) {
    Set-Content -LiteralPath (Join-Path $fixtureRoot 'Editor.Core/Model/Probe.cs') -Value "class Probe { void M() { $Body } }"
    $output = & $script -Root $fixtureRoot -Bundle (Join-Path $fixtureRoot 'none.js') *>&1 | Out-String
    if ($LASTEXITCODE -ne $ExpectExit) { throw "FAIL $Scenario`: expected exit $ExpectExit, got $LASTEXITCODE. $output" }
    Write-Host "PASS $Scenario"
}

try {
    New-Item -ItemType Directory -Path (Join-Path $fixtureRoot 'Editor.Core/Model') | Out-Null
    Copy-Item -LiteralPath $specs -Destination (Join-Path $fixtureRoot 'Editor.Core/Specs') -Recurse

    # PR #229 review: every quoted lower-case word of Specs/ counted as a key, so the alphabet, a list value or a link
    # scheme in Model/ failed the gate. Only the rows' keys count.
    Assert-Gate 'quoted words of Specs/ that are not row keys pass' 'var a = "mailto:x"; var b = "bullet"; var c = "number"; var d = "abcdefghijklmnopqrstuvwxyz";' 0
    Assert-Gate 'a row key as a literal fails' 'var a = "bold";' 1
    Assert-Gate 'a prefix row key with an id fails' 'var a = "deleted:A.1";' 1
    Assert-Gate 'a row key through its constant fails' 'var a = SpecTable . Italic;' 1
    Assert-Gate 'a key in a comment passes' 'var a = 1; // "bold"' 0

    Write-Host 'All rows passed.'
}
finally {
    Remove-Item -LiteralPath $fixtureRoot -Recurse -Force -ErrorAction SilentlyContinue
}

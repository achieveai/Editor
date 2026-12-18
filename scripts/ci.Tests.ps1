# Checks of the helpers scripts/ci.ps1 relies on: the TRX gate (a run counts only when it executed tests and skipped or
# failed none) and the package dependency check. Needs no build. Run it in pwsh.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$fixtureRoot = Join-Path ([IO.Path]::GetTempPath()) ('editor-ci-tests-' + [Guid]::NewGuid().ToString('N'))
$failures = 0
try {
    . (Join-Path $PSScriptRoot 'Test-TrxRan.ps1')
    function Write-Fixture([string] $Relative, [string] $Text) {
        $path = Join-Path $fixtureRoot $Relative
        New-Item -ItemType Directory -Path (Split-Path $path -Parent) -Force | Out-Null
        [IO.File]::WriteAllText($path, $Text)
    }
    function Assert-Trx([string] $Scenario, [string] $Executed, [string] $Passed, [string] $NotExecuted, [string] $Failed, [string] $Expect, [string] $Drop = '', [string] $Total = $Executed) {
        $folder = Join-Path $fixtureRoot ('trx-' + [Guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $folder -Force | Out-Null
        if ($Executed) {
            $counters = "<Counters total=`"$Total`" executed=`"$Executed`" passed=`"$Passed`" failed=`"$Failed`" notExecuted=`"$NotExecuted`" />"
            if ($Drop) { $counters = $counters -replace " $Drop=`"[^`"]*`"", '' }
            [IO.File]::WriteAllText((Join-Path $folder 'results.trx'), "<TestRun><ResultSummary outcome=`"Completed`">$counters</ResultSummary></TestRun>")
        }
        $got = Get-TrxProblem $folder
        if ($Expect -and ($null -eq $got -or -not $got.Contains($Expect))) { Write-Host "FAIL $Scenario`: expected '$Expect', got '$got'"; $script:failures++ }
        elseif (-not $Expect -and $null -ne $got) { Write-Host "FAIL $Scenario`: expected a counting run, got '$got'"; $script:failures++ }
        else { Write-Host "PASS $Scenario" }
    }
    Assert-Trx 'a run that executed tests and skipped none counts' '12' '12' '0' '0' ''
    Assert-Trx 'a run that executed no tests fails' '0' '0' '0' '0' 'executed no tests'
    Assert-Trx 'a run that skipped a test fails' '12' '11' '1' '0' 'skipped or did not execute 1'
    Assert-Trx 'a run with a failed test fails' '12' '11' '0' '1' 'failed 1'
    Assert-Trx 'a run that wrote no results file fails' '' '' '' '' 'wrote no results file'
    Assert-Trx 'a results file with no skip counter fails' '12' '12' '0' '0' "no valid 'notExecuted' counter" 'notExecuted'
    Assert-Trx 'a results file with no failed counter fails' '12' '12' '0' '0' "no valid 'failed' counter" 'failed'
    Assert-Trx 'a run where not every test passed fails' '12' '10' '0' '0' 'passed 10 of 12'
    Assert-Trx 'a negative skip fails' '1' '1' '-1' '0' "no valid 'notExecuted' counter"
    Assert-Trx 'signed counts fail' '+1' '1' '0' '0' "no valid 'total' counter"
    Assert-Trx 'more executed than reported fails' '2' '1' '0' '0' 'executed 2 of 1' -Total '1'
    Assert-Trx 'more passed than executed fails' '1' '2' '0' '0' 'executed 1 of 2' -Total '2'

    # These files would look like a valid run if their totals were added together before validation.
    Write-Fixture 'opposing/first.trx' '<TestRun><ResultSummary><Counters total="1" executed="2" passed="1" failed="0" notExecuted="0" /></ResultSummary></TestRun>'
    Write-Fixture 'opposing/second.trx' '<TestRun><ResultSummary><Counters total="2" executed="1" passed="2" failed="0" notExecuted="0" /></ResultSummary></TestRun>'
    if (-not (Get-TrxProblem (Join-Path $fixtureRoot 'opposing'))) { throw 'Contradictory reports were allowed to cancel out.' }
    Write-Host 'PASS each report must be consistent on its own'

    . (Join-Path $PSScriptRoot 'Test-Package.ps1')
    function Assert-Dependencies([string] $Scenario, [string] $Dependency, [string[]] $Expected, [string] $Expect) {
        $problems = [System.Collections.Generic.List[string]]::new()
        $folder = Join-Path $fixtureRoot ([Guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $folder | Out-Null
        $file = Join-Path $folder 'Test.1.0.nupkg'
        $zip = [IO.Compression.ZipFile]::Open($file, 'Create')
        try {
            $writer = [IO.StreamWriter]::new($zip.CreateEntry('Test.nuspec').Open())
            try { $writer.Write('<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata><dependencies><group>' + $Dependency + '</group></dependencies></metadata></package>') }
            finally { $writer.Dispose() }
        } finally { $zip.Dispose() }
        Test-Package $folder 'Test' @('Test.nuspec') '1.1.25' $Expected
        if (($Expect -and -not ($problems -join ' ').Contains($Expect)) -or (-not $Expect -and $problems.Count)) {
            Write-Host "FAIL $Scenario`: expected '$Expect', got '$problems'"
            $script:failures++
        } else { Write-Host "PASS $Scenario" }
    }
    $mscorlib = 'Mcqdb.NScript.MsCorlib'
    Assert-Dependencies 'no framework dependency on Core.Net' '' @() ''
    Assert-Dependencies 'an extra versionless dependency fails' '<dependency id="Mcqdb.NScript.MsCorlib" />' @() 'which it should not'
    Assert-Dependencies 'a required versionless dependency fails the pin' '<dependency id="Mcqdb.NScript.MsCorlib" />' @($mscorlib) 'exact pin'
    Assert-Dependencies 'a missing dependency fails' '' @($mscorlib) 'does not depend'
    Assert-Dependencies 'a range fails' '<dependency id="Mcqdb.NScript.MsCorlib" version="[1.1.25,)" />' @($mscorlib) 'exact pin'
    Assert-Dependencies 'attribute order is irrelevant' '<dependency version="[1.1.25]" id="Mcqdb.NScript.MsCorlib" />' @($mscorlib) ''
}
finally {
    Remove-Item -LiteralPath $fixtureRoot -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failures) { Write-Host "FAILED: $failures failing row(s)."; exit 1 }
Write-Host 'All rows passed.'
exit 0

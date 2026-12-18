# Dot-sourced by ci.ps1 (and its tests). A test run that exits 0 proves nothing if it found no tests, so a run counts
# only when its TRX file says at least one test executed, none were skipped and none failed.

# Returns $null when the run counts, else the reason it does not.
function Get-TrxProblem([string] $Folder) {
    $trx = @(Get-ChildItem -LiteralPath $Folder -Filter '*.trx' -Recurse -ErrorAction SilentlyContinue)
    if (-not $trx.Count) { return 'wrote no results file (.trx)' }
    foreach ($file in $trx) {
        $counters = ([xml][IO.File]::ReadAllText($file.FullName)).TestRun.ResultSummary.Counters
        if (-not $counters) { return "$($file.Name) has no counters" }
        # A counter that is missing or not a number is no evidence: a skip count read as 0 because it was left out
        # would pass a run that skipped everything.
        $counts = @{}
        foreach ($name in 'total', 'executed', 'passed', 'failed', 'notExecuted') {
            $value = 0
            if (-not $counters.HasAttribute($name) -or -not [int]::TryParse($counters.GetAttribute($name), [Globalization.NumberStyles]::None, [Globalization.CultureInfo]::InvariantCulture, [ref] $value)) {
                return "$($file.Name) has no valid '$name' counter"
            }
            $counts[$name] = $value
        }
        # Check each report separately so contradictory reports cannot cancel one another out.
        if ($counts.executed -lt 1) { return "$($file.Name) executed no tests" }
        if ($counts.notExecuted) { return "$($file.Name) skipped or did not execute $($counts.notExecuted) test(s)" }
        if ($counts.failed) { return "$($file.Name) failed $($counts.failed) test(s)" }
        if ($counts.executed -ne $counts.total) { return "$($file.Name) executed $($counts.executed) of $($counts.total) test(s)" }
        if ($counts.passed -ne $counts.total) { return "$($file.Name) passed $($counts.passed) of $($counts.total) test(s)" }
    }
    return $null
}

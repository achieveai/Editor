function Get-ZipEntries([string] $Path) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($Path)
    try { return @($zip.Entries | ForEach-Object { $_.FullName }) } finally { $zip.Dispose() }
}

function Test-Package([string] $Folder, [string] $Id, [string[]] $Entries, [string] $NScriptPin, [string[]] $NScriptDependencies) {
    $package = Get-ChildItem -LiteralPath $Folder -Filter "$Id.*.nupkg" | Where-Object { $_.Name -match "^$([regex]::Escape($Id))\.\d" } | Select-Object -First 1
    if (-not $package) { $problems.Add("No $Id package was made."); return }
    $have = Get-ZipEntries $package.FullName
    foreach ($entry in $Entries) {
        if ($have -notcontains $entry) { $problems.Add("$($package.Name) lacks $entry.") }
    }
    # An NScript package must depend on exactly the pinned version ([x]): a host on another version must fail at restore.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($package.FullName)
    try {
        $nuspec = $zip.Entries | Where-Object { $_.FullName -like '*.nuspec' } | Select-Object -First 1
        $reader = [IO.StreamReader]::new($nuspec.Open())
        try { $text = $reader.ReadToEnd() } finally { $reader.Dispose() }
    }
    finally { $zip.Dispose() }
    $found = @{}
    foreach ($dependency in ([xml]$text).SelectNodes("//*[local-name()='dependencies']//*[local-name()='dependency']")) {
        $name = $dependency.GetAttribute('id')
        if ($name -notlike 'Mcqdb.NScript.*') { continue }
        $found[$name] = $true
        $version = $dependency.GetAttribute('version')
        if ($version -ne "[$NScriptPin]") { $problems.Add("$($package.Name) depends on $name $version, not the exact pin [$NScriptPin].") }
    }
    # The set must be the expected one: a missing dependency would let a host build without the framework the DLL needs.
    foreach ($dependency in $NScriptDependencies) {
        if (-not $found.ContainsKey($dependency)) { $problems.Add("$($package.Name) does not depend on $dependency.") }
    }
    foreach ($dependency in $found.Keys) {
        if ($NScriptDependencies -notcontains $dependency) { $problems.Add("$($package.Name) depends on $dependency, which it should not.") }
    }
    Write-Host "$($package.Name): $($have.Count) entries checked."
}

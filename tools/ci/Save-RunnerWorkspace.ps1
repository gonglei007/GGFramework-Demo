#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$RunnerRoot,
    [Parameter(Mandatory)][ValidatePattern('^\d+-\d+-[0-9a-f]{12}$')][string]$InstanceName,
    [Parameter(Mandatory)][string]$ArchiveRoot,
    [switch]$Cleanup,
    [switch]$Full
)
$ErrorActionPreference='Stop'
$root=(Get-Item -LiteralPath $RunnerRoot -Force).FullName
$source=[IO.Path]::GetFullPath((Join-Path $root $InstanceName))
$store=$PSCmdlet.GetUnresolvedProviderPathFromPSPath($ArchiveRoot)
function Assert-Physical([string]$path) {
    $dir=[IO.DirectoryInfo]::new($path)
    while ($dir) {
        if ($dir.LinkTarget -or ($dir.Exists -and ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint))) {
            throw "Refusing redirected path: $dir"
        }
        $dir=$dir.Parent
    }
}
function Assert-Retired {
    Assert-Physical $source
    Assert-Physical $store
    if ([IO.Path]::GetDirectoryName($source) -ne $root -or
        $store.StartsWith($source,[StringComparison]::OrdinalIgnoreCase) -or
        !(Test-Path -LiteralPath "$source/run.cmd" -PathType Leaf) -or
        !(Test-Path -LiteralPath "$source/runner.log" -PathType Leaf) -or
        (Test-Path -LiteralPath "$source/.runner") -or
        (Test-Path -LiteralPath "$source/.credentials") -or
        (Test-Path -LiteralPath "$source/.credentials_rsaparams")) {throw "Not a retired runner: $source"}
    $log=Get-Content -LiteralPath "$source/runner.log" -Tail 24
    if (!($log -match 'Exiting runner') -or (!$Full -and !($log -match 'completed with result: Succeeded'))) {
        throw "Missing completion marker: $source"
    }
    if ($IsWindows) {
        $drives=& "$env:SystemRoot/System32/subst.exe"
        if ($LASTEXITCODE -or ($drives -match [regex]::Escape($source))) {throw "Workspace still mapped: $source"}
    }
}
Assert-Retired
if (!('GGFramework.WorkspaceBackup' -as [type])) {Add-Type -Path "$PSScriptRoot/WorkspaceBackup.cs"}
[IO.Directory]::CreateDirectory($store) | Out-Null
$zip=Join-Path $store "$InstanceName.zip"
if ((Test-Path -LiteralPath $zip) -or (Test-Path -LiteralPath "$zip.sha256")) {throw "Archive already exists: $zip"}
$tmp="$zip.$([guid]::NewGuid().ToString('N')).partial"
$count=[GGFramework.WorkspaceBackup]::CopyAndCompare($source,$tmp,$Full.IsPresent)
$hash=(Get-FileHash -LiteralPath $tmp -Algorithm SHA256).Hash
[IO.File]::Move($tmp,$zip)
[IO.File]::WriteAllText("$zip.sha256",$hash)
if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne [IO.File]::ReadAllText("$zip.sha256")) {throw 'Archive digest mismatch'}
if ($Cleanup) {
    Assert-Retired
    Remove-Item -LiteralPath $source -Force -Recurse -ErrorAction Stop
}
[pscustomobject]@{Archive=$zip;Files=$count;SHA256=$hash;Cleaned=$Cleanup.IsPresent}

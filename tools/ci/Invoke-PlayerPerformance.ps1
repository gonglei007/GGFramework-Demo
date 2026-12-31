#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$RepositoryRoot,
    [Parameter(Mandatory)][string]$OutputRoot,
    [string]$PythonExecutable=$env:GGFRAMEWORK_PYTHON
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/RunnerStorage.ps1"
$storage=Get-RunnerStorage
$priorStorage=Enter-RegressionStorage $storage
try {
$repo=(Resolve-Path -LiteralPath $RepositoryRoot).Path
$player=Join-Path $repo 'unity_project/output/showcase/GGFrameworkDemo.exe'
if (!(Test-Path -LiteralPath $player) -or !(Test-Path -LiteralPath "$repo/unity_project/output/showcase/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll")) {
    throw 'Build the Win64 Mono Development showcase first.'
}
$private=Join-Path $OutputRoot 'performance-private'
$public=Join-Path $OutputRoot 'public'
$raw=Join-Path $private 'performance.json'
if (Test-Path -LiteralPath $private) {throw 'Choose a fresh performance output directory'}
[IO.Directory]::CreateDirectory($private) | Out-Null
[IO.Directory]::CreateDirectory($public) | Out-Null
$revision=(& git -C $repo rev-parse HEAD).Trim()
if ($LASTEXITCODE -or $revision -notmatch '^[a-f0-9]{40}$') {throw 'Missing Git revision'}
$previous=$env:GG_PERFORMANCE_REVISION
try {
    $env:GG_PERFORMANCE_REVISION=$revision
    # Never use -nographics. Launch a hidden graphical Player, separate from the smoke process.
    $argsList=@('-force-d3d11','-screen-fullscreen','0','-screen-width','1280','-screen-height','720',
        '--performance-output',('"{0}"' -f $private),'-logFile',('"{0}/player.log"' -f $private))
    $process=Start-Process -FilePath $player -ArgumentList $argsList -WindowStyle Hidden -PassThru
    if (!$process.WaitForExit(240000)) {
        $process.Kill($true)
        throw 'Performance Player timed out'
    }
    if ($process.ExitCode -or !(Test-Path -LiteralPath $raw)) {throw "Performance Player failed ($($process.ExitCode))"}
    & $PythonExecutable "$PSScriptRoot/verify_performance.py" $raw --revision $revision
    if ($LASTEXITCODE) {throw 'Performance contract failed'}
    Copy-Item -LiteralPath $raw -Destination "$public/performance.json"
} finally {
    $env:GG_PERFORMANCE_REVISION=$previous
}
} finally {
    Exit-RegressionStorage $priorStorage
}

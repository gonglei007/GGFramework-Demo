#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$RepositoryRoot,
    [Parameter(Mandatory)][string]$OutputRoot,
    [Parameter(Mandatory)][ValidateSet('CsAsync','Coroutine')][string]$Backend
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/RunnerStorage.ps1"
$storage=Get-RunnerStorage
$priorStorage=Enter-RegressionStorage $storage
try {
$player = (Resolve-Path -LiteralPath "$RepositoryRoot/unity_project/output/showcase/GGFrameworkDemo.exe").Path
$folder = [IO.Path]::GetFullPath($OutputRoot)
if (Test-Path -LiteralPath $folder) { throw 'Restart verification requires a fresh directory' }
New-Item -ItemType Directory -Path $folder | Out-Null
foreach ($phase in 'interrupt','resume','shop-space','shop-digest','shop-mismatch','shop-broken',
                     'shop-prepare','shop-commit','shop-loss','shop-recover') {
    $arguments = @('-batchmode','-nographics','-logFile',('"{0}/{1}.log"' -f $folder,$phase),
        '--showcase-resume',$phase,'--showcase-output',('"{0}"' -f $folder))
    $process = Start-Process -FilePath $player -WindowStyle Hidden -PassThru -ArgumentList $arguments
    if ($phase -eq 'shop-prepare') {
        $signal = Join-Path $folder 'prepared.txt'
        $timer = [Diagnostics.Stopwatch]::StartNew()
        try {
            while (!(Test-Path -LiteralPath $signal)) {
                if ($process.HasExited -or $timer.Elapsed.TotalSeconds -gt 180) {
                    throw 'Player did not reach the prepared v2 boundary'
                }
                Start-Sleep -Milliseconds 100
            }
            $pending = @(Get-ChildItem -LiteralPath "$folder/shop-recovery" -Directory |
                Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName '.gg-pending') })
            if ($pending.Count -ne 1 -or !(Test-Path -LiteralPath "$($pending[0].FullName)/.catalog") -or
                (Get-Content -LiteralPath $signal -Raw) -cne 'READY v2' -or $process.HasExited) {
                throw 'Expected one verified, uncommitted candidate'
            }
            $candidate = $pending[0].FullName
            $process.Kill($true)
            if (!$process.WaitForExit(15000) -or !$process.ExitCode) { throw 'Player did not stop abnormally' }
            Write-Output "Player $($process.Id) interrupted before v2 commit"
        } finally {
            if (!$process.HasExited) { $process.Kill($true) }
        }
        continue
    }
    if (!$process.WaitForExit(180000)) {
        $process.Kill($true)
        $process.WaitForExit()
        throw "Update $phase timed out"
    }
    if ($process.ExitCode) { throw "Update $phase exited with $($process.ExitCode)" }
    $expected = if ($phase -eq 'interrupt') { "PASS interrupt $Backend v1 262144" }
        elseif ($phase -eq 'resume') { "PASS resume $Backend v2 262144 bytes=262144-" }
        elseif ($phase -in 'shop-commit','shop-loss') { "PASS $phase v2 V2" }
        else { "PASS $phase v1 V1" }
    if ($phase -eq 'shop-commit' -and (Test-Path -LiteralPath $candidate)) {
        throw 'Interrupted candidate survived restart'
    }
    $line = (Get-Content -LiteralPath "$folder/$phase.txt" -Raw).Trim()
    if ($line -cne $expected) { throw "Unexpected restart evidence: $line" }
    Write-Output "Player $($process.Id) $line"
}
} finally {
    Exit-RegressionStorage $priorStorage
}

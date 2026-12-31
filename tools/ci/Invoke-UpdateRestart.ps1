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
foreach ($phase in 'interrupt','resume') {
    $arguments = @('-batchmode','-nographics','-logFile',('"{0}/{1}.log"' -f $folder,$phase),
        '--showcase-resume',$phase,'--showcase-output',('"{0}"' -f $folder))
    $process = Start-Process -FilePath $player -WindowStyle Hidden -PassThru -ArgumentList $arguments
    if (!$process.WaitForExit(180000)) {
        $process.Kill($true)
        $process.WaitForExit()
        throw "Update $phase timed out"
    }
    if ($process.ExitCode) { throw "Update $phase exited with $($process.ExitCode)" }
    $expected = if ($phase -eq 'interrupt') { "PASS interrupt $Backend v1 262144" }
        else { "PASS resume $Backend v2 262144 bytes=262144-" }
    $line = (Get-Content -LiteralPath "$folder/$phase.txt" -Raw).Trim()
    if ($line -cne $expected) { throw "Unexpected restart evidence: $line" }
    Write-Output "Player $($process.Id) $line"
}
} finally {
    Exit-RegressionStorage $priorStorage
}

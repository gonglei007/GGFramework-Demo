#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$WorkRoot,
    [Parameter(Mandatory)][string]$DesktopOutput
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/RunnerStorage.ps1"
$storage=Get-RunnerStorage
$priorStorage=Enter-RegressionStorage $storage
try {
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$clone = Join-Path $WorkRoot 'demo'
$profileTool = Join-Path $PSScriptRoot 'csasync_profile.py'
$python = $env:GGFRAMEWORK_PYTHON
if (Test-Path -LiteralPath $WorkRoot) { throw 'Choose a fresh folder outside the repository' }
$evidence = Join-Path $DesktopOutput 'public'
if (!(Test-Path -LiteralPath "$evidence/results.json")) { throw 'Run the installed desktop profile first' }
& $python $profileTool installed $root
if ($LASTEXITCODE) { throw 'Missing installed CsAsync assemblies' }
$revision = git -C $root rev-parse HEAD
if ($LASTEXITCODE -or $revision -ne (Get-Content "$evidence/results.json" -Raw | ConvertFrom-Json).commit) {
    throw 'Installed profile does not match this checkout'
}
& "$PSScriptRoot/Invoke-UpdateRestart.ps1" -RepositoryRoot $root -Backend CsAsync -OutputRoot "$DesktopOutput/private/restart"
git clone --quiet --no-hardlinks $root $clone
if ($LASTEXITCODE) { throw 'Cannot create isolated fallback clone' }
git -C $clone checkout --quiet --detach $revision
if ($LASTEXITCODE) { throw 'Cannot check out the tested revision' }
& $python $profileTool prepare $clone
if ($LASTEXITCODE) { throw 'Cannot prepare coroutine profile' }
try {
    & "$PSScriptRoot/Initialize-DemoPackages.ps1" -ProjectPath "$clone/unity_project" -Target Win64 -LogDirectory "$WorkRoot/import"
    & "$PSScriptRoot/Invoke-UnityRegression.ps1" -RepositoryRoot $clone -OutputRoot "$WorkRoot/regression"
} catch {
    # The workflow uploads only DesktopOutput/public. Never export private logs.
    $original = $_
    try {
        & $python "$PSScriptRoot/coroutine_failure.py" "$WorkRoot/regression" "$evidence/coroutine-failure.json"
    } catch {
        Write-Warning 'Could not summarize the coroutine failure.'
    }
    throw $original
}
& $python $profileTool fallback $clone
if ($LASTEXITCODE) { throw 'Unexpected CsAsync assemblies in fallback build' }
& "$PSScriptRoot/Invoke-UpdateRestart.ps1" -RepositoryRoot $clone -Backend Coroutine -OutputRoot "$WorkRoot/regression/private/restart"
Copy-Item -LiteralPath "$WorkRoot/regression/public/results.json" -Destination "$evidence/coroutine-results.json"
} finally {
    Exit-RegressionStorage $priorStorage
}

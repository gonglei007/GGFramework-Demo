#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$WorkRoot,
    [Parameter(Mandatory)][string]$DesktopOutput
)
$ErrorActionPreference = 'Stop'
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
git clone --quiet --no-hardlinks $root $clone
if ($LASTEXITCODE) { throw 'Cannot create isolated fallback clone' }
git -C $clone checkout --quiet --detach $revision
if ($LASTEXITCODE) { throw 'Cannot check out the tested revision' }
& $python $profileTool prepare $clone
if ($LASTEXITCODE) { throw 'Cannot prepare coroutine profile' }
& "$PSScriptRoot/Initialize-DemoPackages.ps1" -ProjectPath "$clone/unity_project" -Target Win64 -LogDirectory "$WorkRoot/import"
try {
    & "$PSScriptRoot/Invoke-UnityRegression.ps1" -RepositoryRoot $clone -OutputRoot "$WorkRoot/regression"
    & $python $profileTool fallback $clone
    if ($LASTEXITCODE) { throw 'Unexpected CsAsync assemblies in fallback build' }
    Copy-Item -LiteralPath "$WorkRoot/regression/public/results.json" -Destination "$evidence/coroutine-results.json"
} catch {
    # The workflow uploads only DesktopOutput/public. Never export private logs.
    $original = $_
    try {
        & $python "$PSScriptRoot/coroutine_failure.py" "$WorkRoot/regression" "$evidence/coroutine-failure.json" $revision
        if ($LASTEXITCODE) {throw 'Failure archive verification failed'}
    } catch {
        Write-Warning 'Coroutine evidence capture or SHA-256 verification failed. Do not rely on this archive.'
    }
    throw $original
}

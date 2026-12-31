#Requires -Version 7.2
# Run in a disposable clone after Invoke-UnityRegression.ps1 has prepared bundles and a development Player.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$RepositoryRoot,
    [Parameter(Mandatory)][string]$OutputRoot,
    [string]$UnityEditor = $env:GGFRAMEWORK_UNITY_EDITOR,
    [switch]$WithoutDiagnostics
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/RegressionProcess.ps1"
$project = (Resolve-Path -LiteralPath "$RepositoryRoot/unity_project").Path
$editor = (Resolve-Path -LiteralPath $UnityEditor).Path
$folder = [IO.Path]::GetFullPath($OutputRoot)
if (Test-Path -LiteralPath $folder) { throw 'Use a fresh directory for each run' }
if (Test-Path -LiteralPath "$project/Temp/UnityLockfile") { throw 'Close the project first' }
$variant = if ($WithoutDiagnostics) { 'off' } else { 'on' }
$build = if ($WithoutDiagnostics) { 'star-no-diagnostics' } else { 'showcase' }
$player = "$project/output/$build/GGFrameworkDemo.exe"
$config = Get-Content "$RepositoryRoot/ci/unity-regression.json" -Raw | ConvertFrom-Json
$expected = @((($config.stages | Where-Object name -eq 'player-startup').reports[0].required) |
    Where-Object { $_ -clike 'Star continuity *' } | ForEach-Object { "PASS: $_" })
if ($expected.Count -ne 13) { throw 'Unexpected continuity contract' }
New-Item -ItemType Directory -Path $folder | Out-Null

function Invoke-StarProcess([string]$exe, [string]$log, [string[]]$options) {
    $arguments = @('-batchmode','-nographics','-logFile',('"{0}"' -f $log)) + $options
    $proc = Start-RegressionProcess -Executable $exe -Arguments $arguments -DemoEditor ($exe -eq $editor)
    if (!$proc.WaitForExit(1800000)) {
        $proc.Kill()
        $proc.WaitForExit()
        throw "Timeout: $log"
    }
    if ($exe -eq $editor) { Wait-UnityProjectRelease $project $log | Out-Host }
    if ($proc.ExitCode -ne 0) { throw "Failed ($($proc.ExitCode)): $log" }
    return $proc.Id
}

$editorOptions = @('-projectPath',('"{0}"' -f $project),'-executeMethod')
$tools = 'GGFramework.Demo.Editor.ShowcaseTools'
$rsp = "$project/Assets/csc.rsp"
$symbol = '-define:GG_DEMO_NO_DIAGNOSTICS'
$guid = [guid]::NewGuid().ToString('N')
$created = $false
try {
    if ($WithoutDiagnostics) {
        if ((Test-Path -LiteralPath $rsp) -or (Test-Path -LiteralPath "$rsp.meta")) {
            throw 'Refusing to overwrite an existing compiler response file or meta'
        }
        New-Item -ItemType File -Path $rsp -Value $symbol | Out-Null
        $created = $true
        New-Item -ItemType File -Path "$rsp.meta" -Value ("fileFormatVersion: 2{0}guid: {1}{0}" -f [Environment]::NewLine,$guid) | Out-Null
        Invoke-StarProcess $editor "$folder/build.log" ($editorOptions + @("$tools.BuildStarFlightProbe",'-quit')) | Out-Null
    }
    if (!(Test-Path -LiteralPath $player -PathType Leaf)) { throw "Missing development Player: $player" }
    foreach ($side in 'editor','player') {
        $dir = "$folder/$side"
        New-Item -ItemType Directory -Path $dir | Out-Null
        $save = "$dir/progress/offline.json"
        $score = 0
        $writer = 0
        foreach ($phase in 'write','read','online') {
            $options = @('--showcase-star-phase',$phase,'--showcase-star-diagnostics',$variant,
                '--showcase-output',('"{0}"' -f $dir))
            $log = "$dir/$phase.log"
            if ($side -eq 'editor') {
                $processId = Invoke-StarProcess $editor $log ($editorOptions + "$tools.RunStartupSmokeTests" + $options)
            } else {
                $processId = Invoke-StarProcess $player $log (@('--showcase-startup') + $options)
            }
            $report = "$dir/startup-results.txt"
            $rows = Get-Content -LiteralPath $report
            $rows | Set-Content "$dir/$phase.txt" -Encoding utf8NoBOM
            if ($rows[0] -cne 'SUCCESS' -or $rows[-1] -cne "PASS: Star phase $phase" -or
                $rows -cnotcontains "PASS: Star diagnostics $variant" -or
                $rows -cnotcontains 'PASS: Star phase entered the active lobby') { throw "Invalid $phase report" }
            $data = Get-Content -LiteralPath $save -Raw | ConvertFrom-Json -AsHashtable
            if ($phase -eq 'write') {
                $writer = $processId
                $score = $data.dawn
                if ($score -le 0 -or $data.Count -ne 1) { throw 'Expected one saved victory' }
            } elseif ($processId -eq $writer -or $data.dawn -ne $score -or $data.reef -le 0 -or $data.Count -ne 2) {
                throw 'Restart did not preserve stage one and unlock the next stage'
            }
            if ($phase -eq 'online') {
                $actual = @($rows | Where-Object { $_ -clike 'PASS: Star continuity *' })
                if (Compare-Object $expected $actual -CaseSensitive) { throw 'Online evidence differs from contract' }
            } elseif ($rows -cnotcontains "PASS: Star first score $score" -or
                $rows -cnotcontains 'PASS: Star offline returns to clean harbor' -or
                ($phase -eq 'read' -and $rows -cnotcontains 'PASS: Star restart timeout releases the second target')) {
                throw 'Incomplete offline evidence'
            }
            "$side $variant $phase pid=$processId first=$score stages=$($data.Count)" |
                Tee-Object -FilePath "$folder/summary.txt" -Append
        }
    }
} finally {
    # Only restore the two files created for this disposable build, never an existing project setting.
    if ($created -and (Get-Content -LiteralPath $rsp -Raw) -ceq $symbol) {
        Remove-Item -LiteralPath $rsp
        if ((Test-Path -LiteralPath "$rsp.meta") -and (Get-Content -LiteralPath "$rsp.meta") -ccontains "guid: $guid") {
            Remove-Item -LiteralPath "$rsp.meta"
        }
    }
}

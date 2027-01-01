#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProjectPath,
    [Parameter(Mandatory)][string]$LogDirectory,
    [Parameter(Mandatory)][ValidateSet('Win64','Android')][string]$Target,
    [string]$UnityEditor=$env:GGFRAMEWORK_UNITY_EDITOR
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/RunnerStorage.ps1"
$storage=Get-RunnerStorage
$priorStorage=Enter-RegressionStorage $storage
try {
. "$PSScriptRoot/RegressionProcess.ps1"
$project=(Resolve-Path -LiteralPath $ProjectPath).Path
$lock=Join-Path $project 'Packages/packages-lock.json'
$hash=(Get-FileHash -LiteralPath $lock).Hash
$deps=(Get-Content -LiteralPath $lock -Raw | ConvertFrom-Json -AsHashtable).dependencies
# Channels preview.1 owned the Hosting types itself. A mixed installation has two owners.
$channels=$deps['com.gonglei.ggframework.gguser.channels']
$sessionKey='com.gonglei.ggframework.gguser.session'
if ($channels) {
    $expected=$channels.dependencies[$sessionKey]
    $hosted=$deps[$sessionKey]
    if ($expected -and (!$hosted -or !$hosted.version.EndsWith("#session-v$expected"))) {
        throw "GGUser Channels requires Session $expected. Upgrade or roll back both packages."
    }
    if (!$expected -and $hosted) {throw 'Legacy Channels already contains Hosting. Remove Session or upgrade Channels.'}
}
$required=@($deps.Keys | Where-Object {$deps[$_].source -eq 'git'})
if (!$required.Count) {throw 'No locked Demo Git packages'}
[IO.Directory]::CreateDirectory($LogDirectory) | Out-Null

# Cold import only. No build or test command may be replayed here.
for ($attempt=1; $attempt -le 3; $attempt++) {
    $log=Join-Path $LogDirectory "import-$Target-$attempt.log"
    $arguments=@('-batchmode','-nographics','-quit','-job-worker-count','3','-buildTarget',$Target,
        '-projectPath',('"{0}"' -f $project),'-logFile',('"{0}"' -f $log))
    $process=Start-RegressionProcess -Executable $UnityEditor -Arguments $arguments -DemoEditor ($Target -eq 'Win64') -PackageImport
    $startedUtc=$process.StartTime.ToUniversalTime()
    $finished=$process.WaitForExit([int][TimeSpan]::FromMinutes(55).TotalMilliseconds)
    if (!$finished -and (Test-ImportShutdown $log $startedUtc)) {
        Write-Output "Unity $Target import $attempt requested shutdown; waiting up to 90s for the exit code"
        $finished=$process.WaitForExit(90000)
    }
    if (!$finished) {
        $process.Kill($true)
        $process.WaitForExit()
    }
    $elapsed=[int]([datetime]::UtcNow-$startedUtc).TotalSeconds
    Write-Output "[ImportTiming] target=$Target attempt=$attempt seconds=$elapsed exit=$($process.ExitCode) timeout=$(!$finished)"
    $phase='completed'
    if (!$finished -or $process.ExitCode) {
        $phase=Get-ImportFailurePhase $log $startedUtc
        Write-Output "[ImportFailure] phase=$phase"
    }
    $record=[ordered]@{target=$Target;attempt=$attempt;elapsedSeconds=$elapsed;exitCode=$process.ExitCode;timeout=(!$finished);phase=$phase}
    $record | ConvertTo-Json | Set-Content -LiteralPath "$log.json" -Encoding utf8NoBOM
    if (!$finished) {throw "Unity $Target package import $attempt timed out after ${elapsed}s (phase=$phase)"}
    Wait-UnityProjectRelease $project $log
    if ($process.ExitCode -and $phase -eq 'unknown') {
        $phase=Get-ImportFailurePhase $log $startedUtc
        $record.phase=$phase
        $record | ConvertTo-Json | Set-Content -LiteralPath "$log.json" -Encoding utf8NoBOM
    }
    if ($process.ExitCode -and $phase -eq 'native-crash') {throw "Unity $Target crashed during package import $attempt"}
    if ((Get-FileHash -LiteralPath $lock).Hash -ne $hash) {throw 'Package lock changed on import'}
    $missing=@($required | Where-Object {
        # Subpackages from the same Git commit have different UPM cache suffixes.
        $name=$_
        $paths=Get-ChildItem -Path "$project/Library/PackageCache/$name@*/package.json" -ErrorAction SilentlyContinue
        !($paths | Where-Object {(Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json).name -eq $name})
    })
    Write-Output "$Target package import $attempt, missing $($missing.Count) of $($required.Count) locked Git dependencies"
    if (!$missing.Count -and !$process.ExitCode) {
        return
    }
    $upm=Join-Path $project 'Logs/upm.log'
    $upmText=Read-RegressionLog $upm $startedUtc
    if ($upmText) {[IO.File]::WriteAllText((Join-Path $LogDirectory "upm-$Target-$attempt.log"),$upmText)}
    if (!$missing.Count -or $attempt -ge 3 -or $phase -eq 'unknown' -or
        !$upmText -or $upmText -notmatch 'stderr: (?:fatal: .*?(?:Connection was reset|Connection timed out|Could not resolve host|Failed to connect|Could not read from remote repository\.)|[^\r\n]*\(1455\))') {
        throw "Unity package import failed ($($process.ExitCode), phase=$phase). Missing: $($missing -join ', ')"
    }
    Write-Warning 'Transient Git failure while importing missing packages. Retrying import only.'
    Start-Sleep -Seconds (10*$attempt)
}
} finally {
    Exit-RegressionStorage $priorStorage
}

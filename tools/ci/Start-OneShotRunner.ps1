#Requires -Version 7.2
[CmdletBinding(DefaultParameterSetName='Run')]
param(
    [Parameter(Mandatory,ParameterSetName='Run')][ValidatePattern('^gonglei007/GGFramework-(Demo|Core|GGResource|GGNetwork|GGUI|GGUser|GGRendering|GGAudio|GGData)$')][string]$Repository,
    [Parameter(Mandatory,ParameterSetName='Run')][ValidatePattern('^[0-9a-f]{40}$')][string]$Commit,
    [ValidatePattern('\S')][string]$RunnerRoot,
    [string]$UnityEditor='C:/Program Files/Unity/Hub/Editor/6000.7.0f1/Editor/Unity.exe',
    [string]$PythonExecutable=$env:GGFRAMEWORK_PYTHON,
    [string]$SeedRepository,
    [long]$RunId=0,
    [ValidateRange(5,240)][int]$JobTimeoutMinutes=75,
    [ValidateRange(60,900)][int]$QueueTimeoutSeconds=600,
    [ValidatePattern('\S')][string]$UpmCacheRoot,
    [Parameter(Mandatory,ParameterSetName='Preview')][switch]$ShowPaths
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/RunnerWorkspace.ps1"
# Demo runs a second cold import and Windows build without the optional CsAsync package.
if ($Repository -eq 'gonglei007/GGFramework-Demo' -and !$PSBoundParameters.ContainsKey('JobTimeoutMinutes')) {
    $JobTimeoutMinutes=240
}
function Api([string]$Endpoint,[string]$Method='GET') {
    # gh emits UTF-8 even in hidden Windows shells using a legacy code page.
    # A truncated display_title can end in an ellipsis next to the JSON quote.
    $previousEncoding=[Console]::OutputEncoding
    try {
        [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
        $json=& gh api --method $Method $Endpoint
        if ($LASTEXITCODE -ne 0) {throw "GitHub API failed: $Endpoint"}
        return ($json|ConvertFrom-Json)
    } finally {
        [Console]::OutputEncoding=$previousEncoding
    }
}
# Stay in user-owned directories. A drive letter alone does not identify an SSD.
function Get-DefaultRunnerRoot([bool]$CheckDefaultCache) {
    foreach ($base in @($HOME, $env:LOCALAPPDATA) | Select-Object -Unique) {
        if (!$base -or $base.StartsWith('\\')) {continue}
        try {
            $disks=@(Get-Partition -DriveLetter $base[0] | Get-Disk | Get-PhysicalDisk)
            if ($disks.Count -ne 1 -or $disks[0].MediaType -ne 'SSD') {continue}
            $candidate=Join-Path $base '.ggci'
            # An existing junction (including an old upm-cache) could redirect to HDD.
            $check=if ($CheckDefaultCache) {Join-Path $candidate 'upm-cache'} else {$candidate}
            $dir=[IO.DirectoryInfo]::new($check)
            while ($dir) {
                if ($dir.Exists -and ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) {break}
                $dir=$dir.Parent
            }
            if (!$dir) {return $candidate}
        } catch {
            Write-Verbose "Cannot verify SSD for $base. $_"
        }
    }
    throw 'No verified SSD in the user profile or LOCALAPPDATA. Specify -RunnerRoot on a trusted local drive.'
}

# Resolve both explicit and implicit invocations through the same workstation policy.
. "$PSScriptRoot/RunnerStorage.ps1"
$policy=Get-RunnerStorage
if ($policy) {
    if ($RunnerRoot -or $UpmCacheRoot) {
        Write-Verbose '.ggci-location.json takes precedence over -RunnerRoot and -UpmCacheRoot.'
    }
    $root=$policy.RunnerRoot
    $upmCache=$policy.UpmCacheRoot
    $archiveRoot=$policy.ArchiveRoot
} else {
    $root=if ($RunnerRoot) {$PSCmdlet.GetUnresolvedProviderPathFromPSPath($RunnerRoot)} else {Get-DefaultRunnerRoot -CheckDefaultCache (!$UpmCacheRoot)}
    $upmCache=if ($UpmCacheRoot) {$PSCmdlet.GetUnresolvedProviderPathFromPSPath($UpmCacheRoot)} else {Join-Path $root 'upm-cache'}
    $archiveRoot=$null
}
if ($PSCmdlet.ParameterSetName -eq 'Preview') {
    $preview=Get-RunnerWorkspacePaths '?:'
    [pscustomobject]@{RunnerRoot=$root;UpmCacheRoot=$upmCache;Work=$preview.Work;
        HostTemp=$preview.HostTemp;UnityProbeLength=$preview.UnityProbeLength;ArchiveRoot=$archiveRoot;GradleUserHome=$policy.GradleUserHome}
    return
}

if (!(Test-Path -LiteralPath $UnityEditor)) {throw 'Install and activate Unity 6000.7.0f1 for the current Windows user first'}
if (!$PythonExecutable) {
    $python=Get-Command python -ErrorAction SilentlyContinue
    if ($python) {$PythonExecutable=$python.Source}
    else {$PythonExecutable=& py -3 -c 'import sys; print(sys.executable)'}
}
if (!(Test-Path -LiteralPath $PythonExecutable)) {throw 'Supply a Python 3 executable'}
& $PythonExecutable -c 'import sys; assert sys.version_info >= (3, 10)'
if ($LASTEXITCODE -ne 0) {throw 'Python 3.10+ is required'}
$login=(& gh api user --jq .login).Trim()
if ($login -ne $Repository.Split('/')[0]) {throw 'Only the repository owner may launch this workstation runner'}
# Do not register a runner during paired Android endurance, even between APKs.
# Start queue resolution after admission so the owner, SHA and job are still checked.
. "$PSScriptRoot/UnityBuildSlot.ps1"
$buildSlot=Enter-UnityBuildSlot
try {
$deadline=[DateTimeOffset]::UtcNow.AddSeconds($QueueTimeoutSeconds)
$target=$null
$job=$null
do {
    if ($RunId) {$candidates=@(Api "repos/$Repository/actions/runs/$RunId")}
    else {$candidates=@((Api "repos/$Repository/actions/runs?head_sha=$Commit&per_page=30").workflow_runs|Where-Object {$_.path -eq '.github/workflows/unity-regression.yml' -and $_.status -ne 'completed'})}
    foreach ($run in $candidates) {
        if ($run.head_sha -ne $Commit -or $run.actor.login -ne $login -or $run.triggering_actor.login -ne $login -or $run.event -notin @('push','workflow_dispatch') -or $run.path -ne '.github/workflows/unity-regression.yml') {throw 'Run is not the exact owner-triggered trusted commit'}
        $jobs=(Api "repos/$Repository/actions/runs/$($run.id)/jobs").jobs
        $candidate=@($jobs|Where-Object {$_.name -eq 'Unity Regression' -and $_.status -eq 'queued'})
        if ($candidate.Count -eq 1) {$target=$run;$job=$candidate[0];break}
    }
    if (!$target) {Start-Sleep -Seconds 5}
} while (!$target -and [DateTimeOffset]::UtcNow -lt $deadline)
if (!$target) {throw 'No queued Unity job for this exact commit; inspect workflow/contract checks first'}
$label="ggframework-unity-$($target.id)-$($target.run_attempt)"
if ($label -notin $job.labels) {throw 'Run-specific runner label does not match the workflow'}
[IO.Directory]::CreateDirectory($root) | Out-Null
[IO.Directory]::CreateDirectory($upmCache) | Out-Null
$release=Api 'repos/actions/runner/releases/latest'
$asset=@($release.assets|Where-Object {$_.name -match '^actions-runner-win-x64-[0-9.]+\.zip$'})
if ($asset.Count -ne 1 -or $asset[0].digest -notmatch '^sha256:([0-9a-f]{64})$') {throw 'Official runner asset SHA-256 unavailable'}
$expectedDigest=$Matches[1]
if ($asset[0].browser_download_url -notlike 'https://github.com/actions/runner/releases/download/*') {throw 'Unexpected runner download host'}
$archive=Join-Path $root $asset[0].name
if (!(Test-Path -LiteralPath $archive)) {Invoke-WebRequest -Uri $asset[0].browser_download_url -OutFile $archive}
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant() -ne $expectedDigest) {throw 'Runner download checksum mismatch'}
$instance=Join-Path $root ($target.id.ToString()+'-'+$target.run_attempt+'-'+[guid]::NewGuid().ToString('N').Substring(0,12))
New-Item -Path $instance -ItemType Directory -ErrorAction Stop | Out-Null
Expand-Archive -LiteralPath $archive -DestinationPath $instance
Invoke-WithRunnerWorkspace $instance {
    param($Paths)
    $work=$Paths.Work
    $hostTemp=$Paths.HostTemp
    [IO.Directory]::CreateDirectory($hostTemp) | Out-Null
    Write-Output "Runner work: $work"
    Write-Output "TEMP/TMP: $hostTemp"
    Write-Output "UPM_CACHE_ROOT: $upmCache"
    if ($SeedRepository) {
        $seed=(Resolve-Path -LiteralPath $SeedRepository).Path
        $origin=(& git -C $seed remote get-url origin).Trim().TrimEnd('/')
        if ($origin -notin @("https://github.com/$Repository","https://github.com/$Repository.git")) {throw 'Seed Git repository has a different origin'}
        & git -C $seed cat-file -e ($Commit+'^{commit}')
        if ($LASTEXITCODE -ne 0) {throw 'Exact CI commit is absent from the seed'}
        $repoName=$Repository.Split('/')[1]
        $workspace=Join-Path $work "$repoName/$repoName"
        New-Item -ItemType Directory -Path (Split-Path -Parent $workspace) -Force|Out-Null
        & git clone --local --no-hardlinks --no-checkout -- $seed $workspace
        if ($LASTEXITCODE -ne 0) {throw 'Local committed-object seed failed'}
        & git -C $workspace remote set-url origin "https://github.com/$Repository"
        if ($LASTEXITCODE -ne 0) {throw 'Cannot restore the canonical GitHub origin'}
    }
    $name="ggf-once-$($target.id)-$($target.run_attempt)-$([guid]::NewGuid().ToString('N').Substring(0,8))"
    $registrationAttempted=$false
    $oldUnity=$env:GGFRAMEWORK_UNITY_EDITOR
    $oldPython=$env:GGFRAMEWORK_PYTHON
    $oldTemp=$env:TEMP
    $oldTmp=$env:TMP
    $oldGradle=$env:GRADLE_USER_HOME
    $oldArchive=$env:GGFRAMEWORK_ARCHIVE_ROOT
    $oldUpm=$env:UPM_CACHE_ROOT
    Push-Location $instance
    try {
        $token=(Api "repos/$Repository/actions/runners/registration-token" 'POST').token
        # Tokens stay in memory/configuration command arguments; never print them or export licenses.
        $registrationAttempted=$true
        & ./config.cmd --url "https://github.com/$Repository" --token $token --name $name --labels $label --work $work --ephemeral --unattended --disableupdate
        if ($LASTEXITCODE -ne 0) {throw 'Ephemeral runner registration failed'}
        $token=$null
        $env:GGFRAMEWORK_UNITY_EDITOR=$UnityEditor
        $env:GGFRAMEWORK_PYTHON=$PythonExecutable
        $env:TEMP=$hostTemp
        $env:TMP=$hostTemp
        if ($policy) {
            $env:GRADLE_USER_HOME=$policy.GradleUserHome
            $env:GGFRAMEWORK_ARCHIVE_ROOT=$archiveRoot
            Write-Output "GRADLE_USER_HOME: $env:GRADLE_USER_HOME"
            Write-Output "Archive root: $archiveRoot"
        }
        $env:UPM_CACHE_ROOT=$upmCache
        Write-Output "Running one trusted CI job: https://github.com/$Repository/actions/runs/$($target.id)"
        $listener=Start-Process -FilePath $env:ComSpec -ArgumentList @('/d','/c','run.cmd --once') -WorkingDirectory $instance -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $instance 'runner.log') -RedirectStandardError (Join-Path $instance 'runner.stderr.log')
        if (!$listener.WaitForExit($JobTimeoutMinutes*60000)) {$listener.Kill($true);$listener.WaitForExit();throw 'One-shot runner timeout'}
        if ($listener.ExitCode -ne 0) {throw 'Runner process failed; inspect the workflow'}
    } finally {
        $env:GGFRAMEWORK_UNITY_EDITOR=$oldUnity
        $env:GGFRAMEWORK_PYTHON=$oldPython
        $env:TEMP=$oldTemp
        $env:TMP=$oldTmp
        $env:GRADLE_USER_HOME=$oldGradle
        $env:GGFRAMEWORK_ARCHIVE_ROOT=$oldArchive
        $env:UPM_CACHE_ROOT=$oldUpm
        Pop-Location
        if ($registrationAttempted) {
            $remaining=@((Api "repos/$Repository/actions/runners?per_page=100").runners|Where-Object {$_.name -eq $name})
            foreach ($runner in $remaining) {Api "repos/$Repository/actions/runners/$($runner.id)" 'DELETE'|Out-Null}
            Write-Output 'One-shot runner registration removed; no service was installed.'
        }
    }
}
} finally {$buildSlot.Dispose()}
$finishDeadline=[DateTimeOffset]::UtcNow.AddSeconds(120)
do {
    $final=Api "repos/$Repository/actions/runs/$($target.id)"
    if ($final.status -ne 'completed') {Start-Sleep -Seconds 5}
} while ($final.status -ne 'completed' -and [DateTimeOffset]::UtcNow -lt $finishDeadline)
if ($final.status -ne 'completed') {throw "Unity CI not successful: $($final.status) / $($final.conclusion)"}
# Actions has already emptied _temp. Fetch the exact published ZIP first.
if ($archiveRoot) {
    if ($final.head_sha -ne $Commit -or $final.run_attempt -ne $target.run_attempt) {
        throw 'Run identity changed. Workspace retained.'
    }
    $listing=Api "repos/$Repository/actions/runs/$($target.id)/artifacts?per_page=100"
    $artifacts=@($listing.artifacts | Where-Object {
        $_.name -eq "unity-regression-$Commit" -and !$_.expired -and
        [datetimeoffset]$_.created_at -ge [datetimeoffset]$final.run_started_at
    })
    if ($artifacts.Count -ne 1 -or $listing.total_count -ne @($listing.artifacts).Count) {
        throw 'No unique evidence for this attempt. Workspace retained.'
    }
    $artifact=$artifacts[0]
    if ($artifact.digest -cnotmatch '^sha256:[0-9a-f]{64}$' -or $artifact.id -notmatch '^\d+$') {
        throw 'Missing artifact digest. Workspace retained.'
    }
    $file=Join-Path $archiveRoot "$($target.id)-$($target.run_attempt)-$($artifact.id).zip"
    if (Test-Path -LiteralPath $file) {throw 'Existing artifact. Workspace retained.'}
    $tmp="$file.$([guid]::NewGuid().ToString('N')).partial"
    $info=[Diagnostics.ProcessStartInfo]::new('gh')
    $info.UseShellExecute=$false
    $info.CreateNoWindow=$true
    $info.RedirectStandardOutput=$true
    $info.ArgumentList.Add('api')
    $info.ArgumentList.Add("repos/$Repository/actions/artifacts/$($artifact.id)/zip")
    $output=[IO.File]::Open($tmp,[IO.FileMode]::CreateNew)
    try {
        $download=[Diagnostics.Process]::Start($info)
        $download.StandardOutput.BaseStream.CopyTo($output)
        $download.WaitForExit()
    } finally {$output.Dispose()}
    if ($download.ExitCode -or (Get-Item -LiteralPath $tmp).Length -ne $artifact.size_in_bytes -or
        "sha256:$((Get-FileHash -LiteralPath $tmp -Algorithm SHA256).Hash)" -ne $artifact.digest) {
        throw 'Artifact verification failed. Workspace retained.'
    }
    [IO.File]::Move($tmp,$file)
    [IO.File]::WriteAllText("$file.sha256",$artifact.digest.Substring(7))
    if ($final.conclusion -ne 'success') {
        throw "Unity CI $($final.conclusion). Verified evidence: $file. Workspace retained."
    }
    & "$PSScriptRoot/Save-RunnerWorkspace.ps1" -RunnerRoot $root -InstanceName (Split-Path $instance -Leaf) -ArchiveRoot $archiveRoot -Cleanup
}
if ($final.conclusion -ne 'success') {throw "Unity CI not successful: $($final.conclusion)"}
Write-Output "CI job finished for commit $Commit; verify all checks before merging."

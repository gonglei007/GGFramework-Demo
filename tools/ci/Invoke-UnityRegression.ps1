#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$RepositoryRoot,
    [Parameter(Mandatory)][string]$OutputRoot,
    [string]$UnityEditor=$env:GGFRAMEWORK_UNITY_EDITOR,
    [string]$PythonExecutable=$env:GGFRAMEWORK_PYTHON,
    [ValidateRange(60,3600)][int]$ProcessTimeoutSeconds=1800
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/RunnerStorage.ps1"
$storage=Get-RunnerStorage
$priorStorage=Enter-RegressionStorage $storage
try {
$repo=(Resolve-Path -LiteralPath $RepositoryRoot).Path
if (!$UnityEditor) {$UnityEditor='C:/Program Files/Unity/Hub/Editor/6000.7.0f1/Editor/Unity.exe'}
if (!(Test-Path -LiteralPath $UnityEditor)) {throw 'Unity 6000.7.0f1 editor is required'}
$UnityEditor=(Resolve-Path -LiteralPath $UnityEditor).Path
$editorVersion=(Get-Item -LiteralPath $UnityEditor).VersionInfo.ProductVersion
if (!$editorVersion.StartsWith('6000.7.0f1')) {throw 'Editor executable version is not Unity 6000.7.0f1'}
if (!$PythonExecutable) {
    $pythonCommand=Get-Command python -ErrorAction SilentlyContinue
    if ($pythonCommand) {$PythonExecutable=$pythonCommand.Source}
    else {$PythonExecutable=(& py -3 -c 'import sys; print(sys.executable)')}
}
if (!(Test-Path -LiteralPath $PythonExecutable)) {throw 'Set GGFRAMEWORK_PYTHON to a Python 3 executable'}
$configPath=Join-Path $repo 'ci/unity-regression.json'
$config=Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json
if ($env:GITHUB_REPOSITORY -and $env:GITHUB_REPOSITORY -ne $config.repository) {throw 'CI contract repository differs from the workflow repository'}
& $PythonExecutable (Join-Path $PSScriptRoot 'verify_results.py') --contract $configPath
if ($LASTEXITCODE -ne 0) {throw 'Invalid regression contract'}
$output=[IO.Path]::GetFullPath($OutputRoot)
if ($config.packageMode -and ($output -eq $repo -or $output.StartsWith($repo.TrimEnd('\','/')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase))) {throw 'Core test host output must be outside the package root'}
if (Test-Path -LiteralPath $output) {throw 'Use a fresh output directory; old success reports must not be reused'}
$private=Join-Path $output 'private'
$public=Join-Path $output 'public'
New-Item -ItemType Directory -Path $private,$public -Force | Out-Null
if ($config.packageMode) {
    $project=Join-Path $private 'package-host'
    New-Item -ItemType Directory -Path "$project/Assets","$project/Packages","$project/ProjectSettings" -Force | Out-Null
    $package=Get-Content -LiteralPath (Join-Path $repo 'package.json') -Raw|ConvertFrom-Json
    $manifest=@{dependencies=@{($package.name)="file:$($repo.Replace('\','/'))";'com.unity.test-framework'='1.6.0';'com.unity.modules.unitywebrequest'='1.0.0';'com.unity.modules.unitywebrequestwww'='1.0.0';'com.unity.modules.unitywebrequesttexture'='1.0.0'};testables=@($package.name)}
    $manifest|ConvertTo-Json -Depth 5|Set-Content -LiteralPath "$project/Packages/manifest.json" -Encoding utf8NoBOM
    "m_EditorVersion: $($config.unityVersion)"|Set-Content -LiteralPath "$project/ProjectSettings/ProjectVersion.txt" -Encoding utf8NoBOM
} else {$project=(Resolve-Path -LiteralPath (Join-Path $repo $config.projectPath)).Path}
$version=Get-Content -LiteralPath "$project/ProjectSettings/ProjectVersion.txt" -Raw
if ($version -notmatch ('(?m)^m_EditorVersion: '+[regex]::Escape($config.unityVersion)+'\s*$')) {throw 'Project Unity version differs from the contract'}
$commit=(& git -C $repo rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) {throw 'Repository revision unavailable'}
if ($env:GITHUB_SHA -and $env:GITHUB_SHA -ne $commit) {throw 'Checkout differs from the exact CI commit'}
$record=[ordered]@{schemaVersion=1;repository=$config.repository;commit=$commit;unityVersion=$config.unityVersion;environment=@{os=[Runtime.InteropServices.RuntimeInformation]::OSDescription;architecture=[Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString();editorProductVersion=$editorVersion;batchmode=$true};stages=@()}
$failure=$null
. "$PSScriptRoot/RegressionProcess.ps1"

function Complete-EditorChildren([int]$EditorPid,[DateTimeOffset]$Started,[DateTimeOffset]$Finished,[string]$EditorLog) {
    # A root process can exit before ILPP/UPM children. Reusing the project immediately
    # can make Unity's Mono KillLingeringILPPRunner race an already-exiting child.
    $editorDirectory=(Get-Item -LiteralPath $UnityEditor).Directory.FullName+[IO.Path]::DirectorySeparatorChar
    $children=@(Get-CimInstance Win32_Process -Filter "ParentProcessId=$EditorPid" | Where-Object {
        ($_.Name -in @('Unity.ILPP.Runner.exe','Unity.ILPP.Trigger.exe','UnityAutoQuitter.exe','UnityPackageManager.exe','bee_backend.exe','Unity.DataStore.exe') -or
            ($_.Name -eq 'dotnet.exe' -and $_.CommandLine -match '[/\\]VBCSCompiler\.dll"?\s+"?-shutdown"?\s*$') -or
            ($_.Name -eq 'Unity.exe' -and $_.CommandLine -match 'AssetImportWorker')) -and
        $_.ExecutablePath -and $_.ExecutablePath.StartsWith($editorDirectory,[StringComparison]::OrdinalIgnoreCase) -and
        $_.CreationDate.ToUniversalTime() -ge $Started.UtcDateTime.AddSeconds(-1) -and $_.CreationDate.ToUniversalTime() -le $Finished.UtcDateTime.AddSeconds(1)
    })
    foreach ($child in $children) {
        $owned=Get-Process -Id $child.ProcessId -ErrorAction SilentlyContinue
        if ($child.Name -eq 'dotnet.exe') {
            # Only the shutdown request from this Editor, never a shared compiler.
            if ($owned -and !$owned.WaitForExit(180000)) {throw 'Editor compiler shutdown request did not finish'}
            continue
        }
        # Import workers can keep the old Unity Data Store alive after their editor exits.
        # Wait for our own children only. Never kill an editor or a data store.
        if ($child.Name -in @('Unity.exe','Unity.DataStore.exe')) {
            if ($owned -and !$owned.WaitForExit(90000)) {throw "Unity child still holding the project: $($child.Name)"}
            continue
        }
        # Under load, the helper may still be waiting on an import worker or pending I/O.
        # Give it the same grace period as the worker, then fail without killing a shared process.
        if ($owned -and !$owned.WaitForExit(10000)) {
            $label="$($child.Name) PID $($child.ProcessId) for editor $EditorPid"
            Write-Output "Waiting for Unity helper $label"
            if ($owned.WaitForExit(80000)) {continue}
            throw "Owned Unity helper did not finish teardown: $label"
        }
    }
    Wait-UnityProjectRelease $project $EditorLog
}
Push-Location $repo
try {
    foreach ($stage in $config.stages) {
        $name=$stage.name
        $stageReports=@($stage.reports | Where-Object {$null -ne $_})
        $log=Join-Path $private "$name.log"
        $arguments=@('-batchmode','-job-worker-count','2','-logFile',$log)
        $exe=$UnityEditor
        if ($stage.kind -ne 'player') {$arguments+=@('-projectPath',$project)}
        if (!$stage.graphics) {$arguments+='-nographics'}
        if ($stage.kind -eq 'nunit') {$arguments+=@('-runTests','-testPlatform',$stage.platform,'-testResults',(Join-Path $private "$name.xml"))}
        elseif ($stage.kind -eq 'method') {
            $arguments+=@('-executeMethod',$stage.method)
            if ($stage.quit) {$arguments+='-quit'}
        } else {
            $exe=Join-Path $project 'output/showcase/GGFrameworkDemo.exe'
            if (!(Test-Path -LiteralPath (Join-Path $project 'output/showcase/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll'))) {throw 'Expected Windows x64 Mono Player was not built'}
            $playerOutput=Join-Path $private "$name-player"
            New-Item -ItemType Directory -Path $playerOutput -Force|Out-Null
            $arguments+=@("--showcase-$($stage.mode)",'--showcase-output',$playerOutput)
        }
        # Preserve old project reports, then require newly written files for this stage.
        foreach ($report in $stageReports) {
            if ($stage.kind -eq 'player') {continue}
            $old=Join-Path $project $report.source
            if (Test-Path -LiteralPath $old) {
                $archive=Join-Path $private ("previous-"+$name+"-"+[guid]::NewGuid().ToString('N')+'.txt')
                Move-Item -LiteralPath $old -Destination $archive
            }
        }
        foreach ($file in $stage.producedFiles) {
            $old=Join-Path $project $file
            if (Test-Path -LiteralPath $old) {
                Move-Item -LiteralPath $old -Destination (Join-Path $private ("previous-output-"+$name+'-'+[guid]::NewGuid().ToString('N')))
            }
        }
        $started=[DateTimeOffset]::UtcNow
        # ArgumentList is quoted because Windows Start-Process otherwise splits paths with spaces.
        $quoted=@($arguments|ForEach-Object {'"'+$_.Replace('"','\"')+'"'})
        $demoEditor = $config.repository -eq 'gonglei007/GGFramework-Demo' -and $stage.kind -ne 'player'
        $process=Start-RegressionProcess -Executable $exe -Arguments $quoted -DemoEditor $demoEditor
        $timedOut=!$process.WaitForExit($ProcessTimeoutSeconds*1000)
        if ($timedOut) {$process.Kill($true);$process.WaitForExit()}
        $finished=[DateTimeOffset]::UtcNow
        if ($stage.kind -ne 'player') {Complete-EditorChildren $process.Id $started $finished $log}
        $entry=[ordered]@{name=$name;startedUtc=$started.ToString('o');finishedUtc=$finished.ToString('o');exitCode=$process.ExitCode;timedOut=$timedOut;producedFiles=@()}
        # Keep bounded numeric timing records even when the editor aborts before writing SUCCESS.
        if ($name -eq 'editor-smoke' -and (Test-Path -LiteralPath $log)) {
            $timingPattern='^\[SmokeTiming\] phase=[a-z-]{1,24} next=[a-z-]{1,24} totalMs=\d+ phaseMs=\d+ gapMs=\d+ checks=\d+ delta=\d+ leftMs=-?\d+ hotMs=\d+$'
            $entry.smokeTiming=@((Read-RegressionLog $log) -split '\r?\n' | Select-String -Pattern $timingPattern -CaseSensitive |
                Select-Object -First 64 -ExpandProperty Line)
        }
        # A failed process may never have created a report. Preserve its timing
        # and exit status before checking the outputs of successful stages.
        if ($timedOut -or $process.ExitCode -ne 0) {
            $record.stages+=@($entry)
            $record|ConvertTo-Json -Depth 10|Set-Content -LiteralPath (Join-Path $private 'run.json') -Encoding utf8NoBOM
            throw "$name failed (exit=$($process.ExitCode), timeout=$timedOut)"
        }
        foreach ($file in $stage.producedFiles) {
            $path=Join-Path $project $file
            if (!(Test-Path -LiteralPath $path)) {throw "$name did not produce $file"}
            $entry.producedFiles+=@(@{file=$file;sha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()})
        }
        $record.stages+=@($entry)
        $record|ConvertTo-Json -Depth 10|Set-Content -LiteralPath (Join-Path $private 'run.json') -Encoding utf8NoBOM
        for ($i=0;$i -lt $stageReports.Count;$i++) {
            $report=$stageReports[$i]
            $source=if($stage.kind -eq 'player'){Join-Path $playerOutput $report.source}else{Join-Path $project $report.source}
            if (!(Test-Path -LiteralPath $source)) {throw "$name did not produce $($report.source)"}
            if ((Get-Item -LiteralPath $source).LastWriteTimeUtc -lt $started.UtcDateTime.AddSeconds(-2)) {throw "$name produced a stale report"}
            Copy-Item -LiteralPath $source -Destination (Join-Path $private "$name-$i.txt")
        }
    }
    & git -C $repo diff --exit-code -- '*.cs' '*.asmdef'
    if ($LASTEXITCODE -ne 0) {throw 'Unity modified tracked runtime/test source during the run'}
    & $PythonExecutable (Join-Path $PSScriptRoot 'verify_results.py') --contract $configPath --record (Join-Path $private 'run.json') --output (Join-Path $public 'results.json')
    if ($LASTEXITCODE -ne 0) {throw 'Evidence validation failed'}
} catch {
    $failure=$_.Exception.Message
    try { & $PythonExecutable -B (Join-Path $PSScriptRoot 'nunit_summary.py') $OutputRoot }
    catch { Write-Warning 'NUnit failure summary unavailable' }
    [ordered]@{result='Failed';commit=$commit;error=$failure;stages=$record.stages}|ConvertTo-Json -Depth 10|Set-Content -LiteralPath (Join-Path $public 'failure.json') -Encoding utf8NoBOM
    $diagnostics=@(Get-ChildItem -LiteralPath $private -Filter '*.log'|ForEach-Object {
        (Read-RegressionLog $_.FullName) -split '\r?\n' | Select-String -Pattern 'error CS\d+|FAIL:|^.*Exception:|Scripts have compiler errors|Aborting batchmode'|ForEach-Object {
            if ($_.Line -notmatch '(?i)licens|token|password|credential|serial|bearer') {$_.Line.Replace($repo,'<PROJECT>').Replace($env:USERPROFILE,'<USER>')}
        }
    }|Select-Object -First 80)
    $diagnostics|Set-Content -LiteralPath (Join-Path $public 'diagnostics.txt') -Encoding utf8NoBOM
} finally {Pop-Location}
if ($env:GITHUB_STEP_SUMMARY) {
    @("## Unity regression: $($config.repository)","Commit: ``$commit``",("Result: "+$(if($failure){'FAILED'}else{'PASSED'})))|Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY
}
if ($failure) {throw $failure}
Write-Output "Regression passed; public evidence: $public"
} finally {
    Exit-RegressionStorage $priorStorage
}

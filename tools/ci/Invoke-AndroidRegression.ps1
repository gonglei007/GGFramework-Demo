#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutputRoot,
    [string]$UnityEditor=$env:GGFRAMEWORK_UNITY_EDITOR,
    [string]$PythonExecutable=$env:GGFRAMEWORK_PYTHON,
    [ValidateRange(1,16)][int]$BuildThreads=3,
    [scriptblock]$BeforeBuild
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/RunnerStorage.ps1"
$storage=Get-RunnerStorage
$priorStorage=Enter-RegressionStorage $storage
try {
$repo=(Resolve-Path "$PSScriptRoot/../..").Path
$rev=(& git -C $repo rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or ($env:GITHUB_SHA -and $env:GITHUB_SHA -ne $rev)) {throw 'Unexpected checkout'}
if (!(Test-Path -LiteralPath $UnityEditor) -or !(Test-Path -LiteralPath $PythonExecutable)) {throw 'Specify Unity and Python'}
$unity=(Get-Item -LiteralPath $UnityEditor)
if (!$unity.VersionInfo.ProductVersion.StartsWith('6000.7.0f1')) {throw 'Use Unity 6000.7.0f1'}
$android=Join-Path $unity.DirectoryName 'Data/PlaybackEngines/AndroidPlayer'
foreach ($file in 'SDK/build-tools/36.0.0/aapt.exe','NDK/source.properties','OpenJDK/bin/java.exe') {
    if (!(Test-Path -LiteralPath (Join-Path $android $file))) {throw "Missing Android module: $file"}
}
$output=[IO.Path]::GetFullPath($OutputRoot)
if (Test-Path -LiteralPath $output) {throw 'Choose a fresh Android output directory'}
New-Item -ItemType Directory -Path "$output/private","$output/public" | Out-Null
# Isolate platform settings, the build cache and StreamingAssets from all desktop runs.
$stageRoot=if ($env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_TEMP) {
    $env:RUNNER_TEMP
} elseif ($storage) {
    $storage.RunnerRoot
} else {
    Join-Path $HOME '.ggci'
}
[IO.Directory]::CreateDirectory($stageRoot) | Out-Null
$stage=Join-Path $stageRoot ('gg-a-'+[guid]::NewGuid().ToString('N').Substring(0,10))
if (Test-Path -LiteralPath $stage) {throw 'Unexpected staging directory'}
& git -c core.longpaths=true clone --no-hardlinks --local --no-checkout -- $repo $stage
if ($LASTEXITCODE) {throw 'Cannot create isolated Android checkout'}
& git -C $stage -c core.longpaths=true checkout --quiet --detach $rev
if ($LASTEXITCODE) {throw 'Cannot check out Android revision'}
$project=Join-Path $stage 'unity_project'
$log=Join-Path $output 'private/android.log'
$apk=Join-Path $project 'output/android/Showcase.apk'
Write-Output "Isolated Android checkout: $stage"
$envBefore=$env:GGF_ANDROID_COMMIT
$previousThreads=$env:BEE_BUILD_THREADS
try {
    # Editor job workers and CPU affinity do not cap the number of concurrent NDK compilers.
    $env:BEE_BUILD_THREADS=[string]$BuildThreads
    & "$PSScriptRoot/Initialize-DemoPackages.ps1" -ProjectPath $project -Target Android -LogDirectory "$output/private" -UnityEditor $unity.FullName
    if ($BeforeBuild) { & $BeforeBuild }
    $env:GGF_ANDROID_COMMIT=$rev
    $arguments=@('-batchmode','-nographics','-quit','-job-worker-count','3','-buildTarget','Android',
        '-projectPath',('"{0}"' -f $project),'-logFile',('"{0}"' -f $log),
        '-executeMethod','GGFramework.Demo.Editor.AndroidRegressionBuild.Build')
    $process=Start-Process -FilePath $unity.FullName -WindowStyle Hidden -ArgumentList $arguments -PassThru
    if (!$process.WaitForExit(2400000)) {
        $process.Kill($true)
        $process.WaitForExit()
        throw 'Android build timed out'
    }
    . "$PSScriptRoot/RegressionProcess.ps1"
    Wait-UnityProjectRelease $project $log
    if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $apk)) {
        throw "Android build failed ($($process.ExitCode)). See private/android.log and project Logs/upm.log."
    }
    & git -C $stage diff --exit-code --quiet -- '*.cs' '*.asmdef' 'unity_project/Packages'
    if ($LASTEXITCODE) {throw 'Android build changed tracked source or package resolution'}
    Copy-Item -LiteralPath $apk -Destination "$output/private/Showcase.apk"
    & $PythonExecutable "$PSScriptRoot/android_regression.py" --unity $unity.FullName --apk "$output/private/Showcase.apk" --report "$output/public/android.json"
    if ($LASTEXITCODE) {throw 'Android artifact checks failed'}
    & $PythonExecutable "$PSScriptRoot/android_concurrency.py" "$project/Library/Bee" "$output/private/compiler.json" $BuildThreads
    if ($LASTEXITCODE) {throw 'Android compiler concurrency check failed'}
    # Only discard this process's newly created checkout, never the project or output directory.
    . "$PSScriptRoot/AndroidCheckout.ps1"
    Remove-AndroidRegressionCheckout -Stage $stage -StageRoot $stageRoot
} finally {
    $env:GGF_ANDROID_COMMIT=$envBefore
    $env:BEE_BUILD_THREADS=$previousThreads
}
} finally {
    Exit-RegressionStorage $priorStorage
}

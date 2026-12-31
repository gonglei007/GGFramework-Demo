#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutputRoot,
    [string]$UnityEditor=$env:GGFRAMEWORK_UNITY_EDITOR,
    [string]$Python=$env:GGFRAMEWORK_PYTHON,
    [ValidateSet('None','HybridCLR')][string[]]$Modes=@('None','HybridCLR'),
    [ValidateSet('Win64','Android')][string[]]$Targets=@('Win64','Android')
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/../ci/RunnerStorage.ps1"
$storage=Get-RunnerStorage
$priorStorage=Enter-RegressionStorage $storage
try {
$work=[IO.Path]::GetFullPath($OutputRoot)
if (Test-Path -LiteralPath $work) {throw 'Choose a fresh output folder'}
if (!(Test-Path $UnityEditor) -or !(Test-Path $Python)) {throw 'Missing editor or Python'}
if (!(Get-Command openssl -ErrorAction SilentlyContinue)) {$env:Path+=';C:/Program Files/Git/mingw64/bin'}
if ($Targets -contains 'Win64' -and !(Get-Command openssl -ErrorAction SilentlyContinue)) {throw 'Missing OpenSSL'}
New-Item -ItemType Directory -Path $work|Out-Null
. "$PSScriptRoot/MatrixPaths.ps1"
function Get-MatrixSource([string]$Root,[string]$Revision) {
    $name=Split-Path $Root -Leaf
    git init --quiet $root
    if ($LASTEXITCODE) {throw "Cannot create $Name"}
    for ($attempt=1; $attempt -le 3; $attempt++) {
        git -C $root fetch --depth=1 "https://github.com/focus-creative-games/$Name.git" $Revision
        if (!$LASTEXITCODE) {break}
        if ($attempt -lt 3) {Start-Sleep -Seconds (5*$attempt)}
    }
    if ($LASTEXITCODE) {throw "Cannot fetch $Name"}
    git -C $root checkout -q --detach FETCH_HEAD
    if ($LASTEXITCODE -or (git -C $root rev-parse HEAD) -ne $Revision) {throw "Unexpected $Name revision"}
}
$env:BEE_BUILD_THREADS='4'
foreach ($mode in $Modes) {
    $paths=Get-MatrixPaths $work $mode
    $project=$paths.Project
    $options=@()
    if ($mode -eq 'HybridCLR') {
        Get-MatrixSource $paths.UnityPackage 9795afcc307bc8ca4ea3f2e95b89f5a9595df7db
        Get-MatrixSource $paths.Native 9efffe6d22efa1a517428e395542a6867601f3bf
        Get-MatrixSource $paths.Il2Cpp 8b5090008ec8db1971ba9c47fefbd399524ff3bc
        $env:GG_LIBIL2CPP=(Join-Path $paths.Il2Cpp 'libil2cpp')
        Copy-Item -Recurse -LiteralPath (Join-Path $paths.Native 'hybridclr') -Destination "$env:GG_LIBIL2CPP/hybridclr"
        $options=@('--hybrid',$paths.UnityPackage)
    }
    & $Python -B "$PSScriptRoot/setup.py" $project @options
    if ($LASTEXITCODE) {throw "Setup failed for $mode"}
    foreach ($target in $Targets) {
        $log="$work/$mode-$target.log"
        $arguments=@('-batchmode','-nographics','-quit','-job-worker-count','3','-projectPath',('"' + $project + '"'),
            '-buildTarget',$target,'-executeMethod','MatrixBuild.Run','-logFile',('"' + $log + '"'))
        $process=Start-Process -FilePath $UnityEditor -WindowStyle Hidden -ArgumentList $arguments -PassThru
        if (!$process.WaitForExit(2700000)) {
            $process.Kill($true)
            throw "Build timeout $log"
        }
        if ($process.ExitCode -or !(Select-String -Path $log -Quiet -Pattern 'MATRIX BUILD PASS')) {throw "Build failed $log"}
        $check=@()
        if ($target -eq 'Android') {$check=@('--android','--unity',$UnityEditor)}
        & $Python -B "$PSScriptRoot/run.py" $project @check
        if ($LASTEXITCODE) {throw "Verification failed $mode $target"}
    }
}
} finally {
    Exit-RegressionStorage $priorStorage
}

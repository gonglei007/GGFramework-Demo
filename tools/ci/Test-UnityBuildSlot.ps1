#Requires -Version 7.2
$ErrorActionPreference='Stop'
$helper=Join-Path $PSScriptRoot 'UnityBuildSlot.ps1'
. $helper
$dir=Join-Path ([IO.Path]::GetTempPath()) ('unity-slot-'+[guid]::NewGuid().ToString('N'))
function Test-ChildSlot([bool]$Exclusive,[bool]$Expected) {
    # The child exits with its handle open to also exercise process-exit cleanup.
    $action={
        param($helper,$dir,$mode)
        $ErrorActionPreference='Stop'
        . $helper
        try {
            $lease=Enter-UnityBuildSlot -Directory $dir -Endurance:($mode -eq 'exclusive') -TimeoutSeconds 0
            exit 0
        } catch {
            if ($_.Exception.Message -like 'Timed out waiting for the Unity build slot*') {exit 42}
            throw
        }
    }
    $mode=if($Exclusive){'exclusive'}else{'shared'}
    & (Get-Process -Id $PID).Path -NoProfile -NonInteractive -Command $action -args $helper,$dir,$mode
    if ($LASTEXITCODE -ne $(if ($Expected){0}else{42})) {throw "Unexpected $mode result: $LASTEXITCODE"}
}
try {
    $shared=Enter-UnityBuildSlot -Directory $dir -TimeoutSeconds 0
    try {
        Test-ChildSlot $false $true
        Test-ChildSlot $true $false
    } finally {$shared.Dispose()}
    $owner=Enter-UnityBuildSlot -Directory $dir -Endurance -TimeoutSeconds 0
    try {
        Test-ChildSlot $false $false
        Test-ChildSlot $true $false
    } finally {$owner.Dispose()}
    Test-ChildSlot $true $true
    Test-ChildSlot $false $true
    'PASS'
} finally {
    $file=Join-Path $dir 'unity-endurance.lock'
    if(Test-Path -LiteralPath $file){Remove-Item -LiteralPath $file}
    if(Test-Path -LiteralPath $dir){[IO.Directory]::Delete($dir)}
}

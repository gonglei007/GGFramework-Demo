# Cooperating Windows launchers use the same per-user file across clones and drives.
# Open handles are the lock. A leftover empty file never blocks a subsequent build.
function Enter-UnityBuildSlot {
    [CmdletBinding()]
    param(
        [switch]$Endurance,
        [ValidateRange(0,21600)][int]$TimeoutSeconds=7200,
        [string]$Directory=(Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'GGFramework')
    )
    [IO.Directory]::CreateDirectory($Directory) | Out-Null
    $file=Join-Path $Directory 'unity-endurance.lock'
    # Normal CI jobs can still share the machine. Android load must exclude all of them.
    $share=if ($Endurance) {[IO.FileShare]::None} else {[IO.FileShare]::Read}
    $timer=[Diagnostics.Stopwatch]::StartNew()
    $reported=$false
    while ($true) {
        try {
            return [IO.File]::Open($file,[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::Read,$share)
        } catch [IO.IOException] {
            if (($_.Exception.HResult -band 65535) -notin 32,33) {throw}
            $left=$TimeoutSeconds*1000-$timer.ElapsedMilliseconds
            if ($left -le 0) {throw 'Timed out waiting for the Unity build slot. No build started.'}
            if (!$reported) {
                Write-Host '[UnityBuildSlot] Waiting for CI or endurance to finish'
                $reported=$true
            }
            Start-Sleep -Milliseconds ([int][math]::Min([long]5000,[long]$left))
        }
    }
}

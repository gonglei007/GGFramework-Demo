# Cold-import watchdog only. Never grant additional execution time to a test or replay a build.
function Test-ImportShutdown([string]$Log,[datetime]$StartedUtc) {
    if (!(Test-Path -LiteralPath $Log -PathType Leaf) -or
        (Get-Item -LiteralPath $Log).LastWriteTimeUtc -lt $StartedUtc) {return $false}
    return [bool](Get-Content -LiteralPath $Log -Tail 60 |
        Select-String -Quiet -Pattern '^Batchmode quit successfully invoked - shutting down!$')
}

function Start-RegressionProcess([string]$Executable, [string[]]$Arguments, [bool]$DemoEditor) {
    # Unity Ads 4.16.4 can import the mobile resolver and reload scripts during Play Mode.
    # Set its CI opt-out only for this editor child. PowerShell 7.2 lacks -Environment.
    $prior = $env:UNITY_THISISABUILDMACHINE
    try {
        if ($DemoEditor) { $env:UNITY_THISISABUILDMACHINE = '1' }
        Start-Process -FilePath $Executable -WindowStyle Hidden -PassThru -ArgumentList $Arguments
    } finally {
        if ($DemoEditor) { $env:UNITY_THISISABUILDMACHINE = $prior }
    }
}

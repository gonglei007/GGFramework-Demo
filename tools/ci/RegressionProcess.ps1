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

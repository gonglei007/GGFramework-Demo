# A Unity helper can keep the isolated checkout open after a successful APK verification.
function Remove-AndroidRegressionCheckout([string]$Stage, [string]$StageRoot) {
    $parent = (Resolve-Path -LiteralPath $StageRoot -ErrorAction Stop).Path.TrimEnd([IO.Path]::DirectorySeparatorChar)
    for ($attempt = 0; $attempt -le 30; $attempt++) {
        $resolved = (Resolve-Path -LiteralPath $Stage -ErrorAction Stop).Path
        if ((Split-Path $resolved -Parent) -ne $parent -or
            (Split-Path $resolved -Leaf) -notmatch '^gg-a-[0-9a-f]{10}$' -or
            ((Get-Item -LiteralPath $resolved -Force -ErrorAction Stop).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Unexpected staging location'
        }
        try {
            Remove-Item -LiteralPath $resolved -Recurse -Force -ErrorAction Stop
            return
        } catch [IO.IOException], [UnauthorizedAccessException] {
            if ($attempt -eq 30) { throw }
            if ($attempt -eq 0) { Write-Output 'Waiting for the Android staging directory to be released.' }
            Start-Sleep -Seconds 3
        }
    }
}

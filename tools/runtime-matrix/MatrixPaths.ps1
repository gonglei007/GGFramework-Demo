function Get-MatrixPaths([string]$Root, [ValidateSet('None','HybridCLR')][string]$Mode) {
    # On Windows the HybridCLR project and the hybridclr native repo have the same name.
    $src = Join-Path $Root 'src'
    [pscustomobject]@{
        Project = Join-Path $Root $Mode
        UnityPackage = Join-Path $src 'hybridclr_unity'
        Native = Join-Path $src 'hybridclr'
        Il2Cpp = Join-Path $src 'il2cpp_plus'
    }
}

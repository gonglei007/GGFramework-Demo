#Requires -Version 7.2
param([switch]$Check)
$ErrorActionPreference = 'Stop'
$workspace = Resolve-Path "$PSScriptRoot/../.."
foreach ($module in 'Core','GGClient','GGAudio','GGData','GGNetwork','GGRendering','GGResource','GGUI','GGUser') {
    $source = "$workspace/GGFramework-$module/Memory~"
    $package = Get-Content "$source/package.json" -Raw | ConvertFrom-Json
    $name = "com.gonglei.ggframework.$($module.ToLowerInvariant()).memory"
    if ($package.name -ne $name) { throw "Unexpected package: $name" }
    $output = "$PSScriptRoot/../unity_project/Packages/$name"
    if (!$Check) { New-Item -ItemType Directory -Force $output | Out-Null }
    foreach ($file in Get-ChildItem $source -File) {
        $dest = Join-Path $output $file.Name
        if ($Check) {
            if ((Get-Content $dest -Raw).Replace("`r","") -cne (Get-Content $file -Raw).Replace("`r","")) {
                throw "Outdated: $dest"
            }
        } else { Copy-Item -LiteralPath $file.FullName -Destination $dest }
    }
    if (Compare-Object (Get-ChildItem $source -File -Name) (Get-ChildItem $output -File -Name)) {
        throw "Unexpected files: $output"
    }
}

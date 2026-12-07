param([Parameter(Mandatory)][string]$SourceRepository)
$ErrorActionPreference = 'Stop'
$commit = '8416a9a96c818442e77aaaeecc2041c52ece1225'
$repo = Split-Path -Parent $PSScriptRoot
$target = Join-Path $repo 'unity_project/Assets/FrameworkShowcase/ModuleSources/GGUser'
$prefix = 'GGUser/Assets/Scripts/GGUser'
$files = @('Platform/GGGatewayClient.cs', 'Models/PayModels.cs')
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('gguser-demo-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch, $target -Force | Out-Null
$archive = Join-Path $scratch 'source.zip'
$paths = @($files | ForEach-Object { "$prefix/$_" })
git -C $SourceRepository archive --format=zip --output=$archive $commit -- $paths
if ($LASTEXITCODE) { throw "Could not export GGUser commit $commit." }
Expand-Archive -LiteralPath $archive -DestinationPath $scratch
foreach ($file in $files) {
    $name = Split-Path -Leaf $file
    $source = [IO.File]::ReadAllText((Join-Path $scratch "$prefix/$file"))
    [IO.File]::WriteAllText((Join-Path $target $name), (($source -replace '(?m)[ \t]+(?=\r?$)','').TrimEnd() + "`n"))
    $seed = [Text.Encoding]::UTF8.GetBytes("ggframework-demo/gguser/$file")
    $guid = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($seed)).Substring(0,32).ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $target "$name.meta"), "fileFormatVersion: 2`nguid: $guid`n")
}
Write-Output "Imported GGUser $commit."

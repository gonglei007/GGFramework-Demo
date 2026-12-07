param([Parameter(Mandatory)][string]$SourceRepository)
$ErrorActionPreference = 'Stop'
$commit = 'f0349f60bbccd741c6581889c7c05339bb1aec0e'
$repo = Split-Path -Parent $PSScriptRoot
$target = Join-Path $repo 'unity_project/Assets/FrameworkShowcase/ModuleSources/GGUser'
$prefix = 'GGUser/Assets/Scripts/GGUser'
$files = @("$prefix/Auth/GameServerSession.cs", "$prefix/Models/PayModels.cs", 'Integrations/GGNetwork/GGNetworkGameServerTransport.cs')
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('gguser-demo-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch, $target -Force | Out-Null
$archive = Join-Path $scratch 'source.zip'
git -C $SourceRepository archive --format=zip --output=$archive $commit -- $files
if ($LASTEXITCODE) { throw "Could not export GGUser commit $commit." }
Expand-Archive -LiteralPath $archive -DestinationPath $scratch
foreach ($file in $files) {
    $name = Split-Path -Leaf $file
    $source = [IO.File]::ReadAllText((Join-Path $scratch $file))
    [IO.File]::WriteAllText((Join-Path $target $name), (($source -replace '(?m)[ \t]+(?=\r?$)','').TrimEnd() + "`n"))
    $relative = if ($file.StartsWith("$prefix/")) { $file.Substring($prefix.Length + 1) } else { $file }
    $seed = [Text.Encoding]::UTF8.GetBytes("ggframework-demo/gguser/$relative")
    $guid = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($seed)).Substring(0,32).ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $target "$name.meta"), "fileFormatVersion: 2`nguid: $guid`n")
}
Write-Output "Imported GGUser $commit."

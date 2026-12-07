param([Parameter(Mandatory)][string]$SourceRepository)
$ErrorActionPreference = 'Stop'
$commit = '04c42778329d478e9b88865602e8e453eee75faf'
$fullCommit = git -C $SourceRepository rev-parse "$commit^{commit}"
if ($LASTEXITCODE) { throw "GGNetwork commit $commit is unavailable." }
$repo = Split-Path -Parent $PSScriptRoot
$target = Join-Path $repo 'unity_project/Assets/FrameworkShowcase/ModuleSources/GGNetwork/WebSocket'
$prefix = 'GGNetwork/Assets/Scripts/GGNetwork/Socket/WebSocket'
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('ggnetwork-demo-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch, $target -Force | Out-Null
$archive = Join-Path $scratch 'source.zip'
git -C $SourceRepository archive --format=zip --output=$archive $fullCommit -- $prefix
if ($LASTEXITCODE) { throw "Could not export GGNetwork commit $fullCommit." }
Expand-Archive -LiteralPath $archive -DestinationPath $scratch
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $scratch $prefix) -Filter '*.cs') {
    $source = [IO.File]::ReadAllText($file.FullName)
    [IO.File]::WriteAllText((Join-Path $target $file.Name), (($source -replace '(?m)[ \t]+(?=\r?$)','').TrimEnd() + "`n"))
    $seed = [Text.Encoding]::UTF8.GetBytes("ggframework-demo/ggnetwork/websocket/$($file.Name)")
    $guid = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($seed)).Substring(0,32).ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $target "$($file.Name).meta"), "fileFormatVersion: 2`nguid: $guid`n")
}
Write-Output "Imported GGNetwork $fullCommit."

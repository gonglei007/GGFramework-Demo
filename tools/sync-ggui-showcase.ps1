param([Parameter(Mandatory)][string]$SourceRepository)
$ErrorActionPreference = 'Stop'
$commit = 'a26b8e63f01710ac43f424b040204269bd4d14a3'
$repo = Split-Path -Parent $PSScriptRoot
$assets = Join-Path $repo 'unity_project/Assets/FrameworkShowcase'
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('ggui-showcase-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
$prefix = 'GGUI/Assets/Scripts/GGUI'
$folders = @('Abstraction','Adaptors','Bridge','Hosting','Implementation','Systems')
$files = @('UIBase.cs','UIComponent.cs','UIDialog.cs','UILoading.cs','UIPage.cs','UIWaiting.cs','UIWindow.cs','Utils/ComponentUtil.cs')
$scene = 'GGUI/Assets/Demo/UguiDemo.unity'
$script = 'GGUI/Assets/Demo/Scripts/UguiDemo.cs'
$paths = @(foreach ($folder in $folders) { "$prefix/$folder"; "$prefix/$folder.meta" })
$paths += @(foreach ($file in $files) { "$prefix/$file"; "$prefix/$file.meta" })
$paths += @($scene, "$scene.meta", $script, "$script.meta")
$archive = Join-Path $scratch 'source.zip'
git -C $SourceRepository archive --format=zip --output=$archive $commit -- $paths
if ($LASTEXITCODE) { throw "GGUI commit $commit could not be exported." }
Expand-Archive -LiteralPath $archive -DestinationPath $scratch
$vendor = Join-Path $assets 'ModuleSources/GGUI'
New-Item -Force -ItemType Directory -Path $vendor | Out-Null
Copy-Item -Path (Join-Path $scratch "$prefix/*") -Destination $vendor -Recurse -Force
foreach ($meta in Get-ChildItem -LiteralPath $vendor -Filter '*.meta' -Recurse) {
    if ($meta.Name -eq 'UguiDemo.cs.meta') { continue }
    $relative = [IO.Path]::GetRelativePath($vendor, $meta.FullName).Replace('\', '/')
    $seed = [Text.Encoding]::UTF8.GetBytes("ggframework-demo/ggui/$relative")
    $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($seed))
    $guid = $hash.Substring(0, 32).ToLowerInvariant()
    $metaText = [IO.File]::ReadAllText($meta.FullName)
    [IO.File]::WriteAllText($meta.FullName, ($metaText -replace '(?m)^guid: [0-9a-f]+', "guid: $guid"))
}
Copy-Item -LiteralPath (Join-Path $scratch $scene), (Join-Path $scratch "$scene.meta") -Destination (Join-Path $assets 'Scenes') -Force
Copy-Item -LiteralPath (Join-Path $scratch "$script.meta") -Destination $vendor -Force
# Put the sample in a namespace so the project's existing global UI classes cannot shadow the imported API.
$source = [IO.File]::ReadAllText((Join-Path $scratch $script))
$index = $source.IndexOf('public sealed class UguiDemo')
if ($index -lt 0) { throw 'Unexpected upstream demo structure.' }
$adapted = $source.Substring(0, $index) + "namespace GGFramework.GGUI`n{`n" + $source.Substring($index).TrimEnd() + "`n}`n"
[IO.File]::WriteAllText((Join-Path $vendor 'UguiDemo.cs'), $adapted)
Write-Output "Imported GGUI ${commit}. Temporary source archive: $scratch"

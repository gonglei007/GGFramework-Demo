param([Parameter(Mandatory)][string]$SourceRepository)
$ErrorActionPreference = 'Stop'
$commit = '6a40183dfc03df1d68ec3062c5123f3fcf441716'
$repo = Split-Path -Parent $PSScriptRoot
$target = Join-Path $repo 'unity_project/Assets/FrameworkShowcase/ModuleSources/GGResource'
$prefix = 'GGResource/Assets/Scripts/GGResource'
$nativeLoader = 'Resource/NativeBundleLoader.cs'
$files = @('Systems/ResourceSystem.cs', 'Resource/ResourceItem.cs', 'Resource/ResourceObject.cs', $nativeLoader)
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('ggresource-demo-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch, $target -Force | Out-Null
$archive = Join-Path $scratch 'source.zip'
$paths = @($files | ForEach-Object { "$prefix/$_" })
git -C $SourceRepository archive --format=zip --output=$archive $commit -- $paths
if ($LASTEXITCODE) { throw "Could not export GGResource commit $commit." }
Expand-Archive -LiteralPath $archive -DestinationPath $scratch
foreach ($file in $files) {
    $name = Split-Path -Leaf $file
    if ($file -eq $nativeLoader) {
        Copy-Item -LiteralPath (Join-Path $scratch "$prefix/$file") -Destination (Join-Path $target $name) -Force
        [IO.File]::WriteAllText((Join-Path $target "$name.meta"), "fileFormatVersion: 2`nguid: 988f74a0af904f539d106d320537ed67`n")
        continue
    }
    $source = [IO.File]::ReadAllText((Join-Path $scratch "$prefix/$file"))
    if ($name -eq 'ResourceSystem.cs') {
        $original = 'public class ResourceSystem : Singleton<ResourceSystem>'
        if (!$source.Contains($original)) { throw 'Unexpected upstream ResourceSystem declaration.' }
        # Demo owns this instance and its backend. It must not set the legacy global singleton shutdown flag.
        $source = $source.Replace($original, 'public partial class ResourceSystem : MonoBehaviour')
        $source = $source.Replace('SimulationSetting.IsSimulationMode', 'UseProjectSimulation')
        $marker = '        bool finished = false;'
        if ([regex]::Matches($source, [regex]::Escape($marker)).Count -ne 1) {
            throw 'Unexpected upstream Bundle read hook.'
        }
        $source = $source.Replace($marker,
            "        if (TryReadShowcaseBundle(bundleName, assetName, onLoaded, onFinish)) return;`n`n$marker")
    }
    $index = $source.IndexOf('public ')
    if ($name -eq 'ResourceSystem.cs') { $index = $source.IndexOf('/**') }
    if ($index -lt 0) { throw "Unexpected source layout: $file" }
    $source = $source.Substring(0,$index) + "namespace GGFramework.Demo.ResourceGroups`n{`n" +
        $source.Substring($index).TrimEnd() + "`n}`n"
    $source = $source -replace '(?m)[ \t]+(?=\r?$)',''
    [IO.File]::WriteAllText((Join-Path $target $name), $source)
    $seed = [Text.Encoding]::UTF8.GetBytes("ggframework-demo/ggresource/$file")
    $guid = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($seed)).Substring(0,32).ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $target "$name.meta"), "fileFormatVersion: 2`nguid: $guid`n")
}
Write-Output "Imported GGResource $commit into $target."

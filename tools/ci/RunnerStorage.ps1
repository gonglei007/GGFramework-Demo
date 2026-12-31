# A configured workstation has one storage policy for all repositories and launch modes.
function Assert-PhysicalDirectory([string]$Path) {
    $dir=[IO.DirectoryInfo]::new($Path)
    while ($dir) {
        if (!$dir.Exists -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Missing or redirected -RunnerRoot storage: $dir"
        }
        $dir=$dir.Parent
    }
}

function Get-RunnerStorage {
    $file=Join-Path $HOME '.ggci-location.json'
    if (!(Test-Path -LiteralPath $file)) {return}
    $config=Get-Content -LiteralPath $file -Raw -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
    if ($config.runnerRoot -isnot [string] -or ![IO.Path]::IsPathFullyQualified($config.runnerRoot) -or
        ($null -ne $config.cleanupAfterArchive -and $config.cleanupAfterArchive -isnot [bool])) {
        throw 'Invalid -RunnerRoot or cleanupAfterArchive in .ggci-location.json'
    }
    $root=[IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($config.runnerRoot))
    $upm=Join-Path $root 'upm-cache'
    $archive=if ($config.cleanupAfterArchive) {Join-Path $root 'archives'}
    $gradle=Join-Path $root 'gradle'
    if ($null -ne $config.gradleUserHome) {
        if ($config.gradleUserHome -isnot [string] -or ![IO.Path]::IsPathFullyQualified($config.gradleUserHome)) {
            throw 'Invalid gradleUserHome in .ggci-location.json'
        }
        $gradle=[IO.Path]::GetFullPath($config.gradleUserHome)
        if ([IO.Path]::GetPathRoot($gradle) -ne [IO.Path]::GetPathRoot($root)) {throw 'Gradle must share the -RunnerRoot drive'}
    }
    foreach ($path in @($root,$upm,$archive,$gradle)) {
        if (!$path) {continue}
        if ($path -eq $gradle -and !$config.gradleUserHome -and !(Test-Path -LiteralPath $path)) {continue}
        Assert-PhysicalDirectory $path
    }
    [pscustomobject]@{RunnerRoot=$root;UpmCacheRoot=$upm;ArchiveRoot=$archive;GradleUserHome=$gradle}
}

function Assert-RunnerJobStorage($Storage) {
    # Resolve the short drive assigned by RunnerWorkspace.ps1 before checking the actual work tree.
    $drive=[IO.Path]::GetPathRoot($env:GITHUB_WORKSPACE).TrimEnd('\')
    if (!('GGFramework.StorageDrive' -as [type])) {
        Add-Type -Namespace GGFramework -Name StorageDrive -MemberDefinition @"
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        private static extern uint QueryDosDevice(string name, System.Text.StringBuilder target, int length);
        public static string Target(string drive) {
            var value = new System.Text.StringBuilder(32768);
            if (QueryDosDevice(drive, value, value.Capacity) == 0)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            if (!value.ToString().StartsWith(@"\??\", StringComparison.Ordinal))
                throw new InvalidOperationException("Expected a mapped one-shot runner drive");
            return value.ToString(4, value.Length - 4);
        }
"@
    }
    $instance=[GGFramework.StorageDrive]::Target($drive)
    $prefix="$env:GITHUB_RUN_ID-$env:GITHUB_RUN_ATTEMPT-"
    if ((Split-Path $instance -Parent) -ne $Storage.RunnerRoot -or
        (Split-Path $instance -Leaf) -notmatch ('^'+[regex]::Escape($prefix)+'[0-9a-f]{12}$') -or
        !$env:GITHUB_WORKSPACE.StartsWith("$drive\work\",[StringComparison]::OrdinalIgnoreCase) -or
        $env:RUNNER_TEMP -ne "$drive\work\_temp" -or $env:TEMP -ne "$drive\host-temp" -or $env:TMP -ne $env:TEMP -or
        $env:UPM_CACHE_ROOT -ne $Storage.UpmCacheRoot -or $env:GRADLE_USER_HOME -ne $Storage.GradleUserHome -or
        [string]$env:GGFRAMEWORK_ARCHIVE_ROOT -ne [string]$Storage.ArchiveRoot) {
        throw 'Runner storage differs from .ggci-location.json. Start the current Demo launcher.'
    }
    Assert-PhysicalDirectory (Join-Path $instance 'work')
    Write-Host "Verified runner storage: $instance, $($Storage.UpmCacheRoot), $($Storage.GradleUserHome), $($Storage.ArchiveRoot)"
}

function Enter-RegressionStorage($Storage) {
    if (!$Storage) {return}
    if ($env:GITHUB_ACTIONS -eq 'true') {
        Assert-RunnerJobStorage $Storage
        return
    }
    $temp=Join-Path $Storage.RunnerRoot 'host-temp'
    [IO.Directory]::CreateDirectory($temp) | Out-Null
    Assert-PhysicalDirectory $temp
    $previous=@{TEMP=$env:TEMP;TMP=$env:TMP;UPM_CACHE_ROOT=$env:UPM_CACHE_ROOT;GRADLE_USER_HOME=$env:GRADLE_USER_HOME}
    $env:TEMP=$env:TMP=$temp
    $env:UPM_CACHE_ROOT=$Storage.UpmCacheRoot
    $env:GRADLE_USER_HOME=$Storage.GradleUserHome
    return $previous
}

function Exit-RegressionStorage($Previous) {
    if (!$Previous) {return}
    foreach ($name in $Previous.Keys) {[Environment]::SetEnvironmentVariable($name,$Previous[$name],'Process')}
}

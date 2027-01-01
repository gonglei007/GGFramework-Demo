# Cold-import watchdog only. Never grant additional execution time to a test or replay a build.
function Test-ImportShutdown([string]$Log,[datetime]$StartedUtc) {
    if (!(Test-Path -LiteralPath $Log -PathType Leaf) -or
        (Get-Item -LiteralPath $Log).LastWriteTimeUtc -lt $StartedUtc) {return $false}
    return [bool](Get-Content -LiteralPath $Log -Tail 60 |
        Select-String -Quiet -Pattern '^Batchmode quit successfully invoked - shutting down!$')
}

# Report the last identifiable activity, never paths or raw asset names.
# A native crash may leave the crash handler alive until the import deadline.
function Get-ImportFailurePhase([string]$Log,[datetime]$StartedUtc) {
    if (!(Test-Path -LiteralPath $Log -PathType Leaf) -or
        (Get-Item -LiteralPath $Log).LastWriteTimeUtc -lt $StartedUtc) {return 'unknown'}
    $phase='unknown'
    switch -Regex -File $Log {
        '^Crash!!!$' {return 'native-crash'}
        '^Batchmode quit successfully invoked - shutting down!$' {$phase='shutdown'}
        '^Starting: .*bee_backend\.exe\b' {$phase='bee'}
        '^ExitCode: ' {if ($phase -eq 'bee') {$phase='bee-exited'}}
        '^Importing .+ with importer ' {if ($phase -ne 'shutdown') {$phase='assets'}}
        '^\[Package Manager\]' {if ($phase -eq 'unknown') {$phase='packages'}}
    }
    return $phase
}

function Start-RegressionProcess([string]$Executable, [string[]]$Arguments, [bool]$DemoEditor, [switch]$PackageImport) {
    # Unity Ads 4.16.4 can import the mobile resolver and reload scripts during Play Mode.
    # Set its CI opt-out only for this editor child. PowerShell 7.2 lacks -Environment.
    # The read-only UPM import can start several git-remote-https helpers.
    # Append a per-process setting without changing any existing Git config entries.
    if ($PackageImport) {
        $oldCount=$env:GIT_CONFIG_COUNT
        if ($oldCount -and $oldCount -notmatch '^[0-9]+$') {throw 'Invalid Git configuration count'}
        $index=[int]$oldCount
        $key="GIT_CONFIG_KEY_$index"
        $value="GIT_CONFIG_VALUE_$index"
        $oldKey=[Environment]::GetEnvironmentVariable($key)
        $oldValue=[Environment]::GetEnvironmentVariable($value)
    }
    $prior = $env:UNITY_THISISABUILDMACHINE
    try {
        if ($DemoEditor) { $env:UNITY_THISISABUILDMACHINE = '1' }
        if ($PackageImport) {
            [Environment]::SetEnvironmentVariable($key,'http.postBuffer')
            [Environment]::SetEnvironmentVariable($value,'1048576')
            $env:GIT_CONFIG_COUNT=[string]($index+1)
        }
        Start-Process -FilePath $Executable -WindowStyle Hidden -PassThru -ArgumentList $Arguments
    } finally {
        if ($DemoEditor) { $env:UNITY_THISISABUILDMACHINE = $prior }
        if ($PackageImport) {
            $env:GIT_CONFIG_COUNT=$oldCount
            [Environment]::SetEnvironmentVariable($key,$oldKey)
            [Environment]::SetEnvironmentVariable($value,$oldValue)
        }
    }
}

# Distinguish an actual timeout from Unity's worker-manager notice followed by
# confirmed Data Store shutdown. Always require project-specific process checks.
function Get-UnityExitState([string]$Log) {
    $state='normal'
    if (Test-Path -LiteralPath $Log -PathType Leaf) {
        $lines=Select-String -LiteralPath $Log -Pattern 'Worker process still running after shutdown timeout|Lingering sessions upon destruction of worker manager|Unity Data Store service shutdown timeout|^Unity Data Store service was successfully shut down'
        foreach ($row in $lines) {
            if ($row.Line -match 'shutdown timeout') {return 'timeout'}
            if ($row.Line -match 'Lingering sessions') {$state='pending'}
            elseif ($state -eq 'pending') {$state='released'}
        }
    }
    return $state
}

function Wait-UnityProjectRelease([string]$ProjectPath,[string]$EditorLog) {
    $cleanPath=$ProjectPath.Replace('\','/').TrimEnd('/')
    $udsPattern='(?:^|\s)"?--uds-log-file"?\s+"?'+[regex]::Escape($cleanPath+'/Logs/UDS-Service.log')+'"?(?:\s|$)'
    $projectPattern='(?:^|\s)"?-projectPath"?\s+"?'+[regex]::Escape($cleanPath)+'/?\"?(?:\s|$)'
    $state=Get-UnityExitState $EditorLog
    $samples=if ($state -in 'timeout','pending') {6} else {1}
    $watch=[Diagnostics.Stopwatch]::StartNew()
    $quiet=0
    $observed=0
    do {
        if ($watch.Elapsed.TotalSeconds -ge 180) {throw 'Project release did not stabilize'}
        $active=0
        foreach ($name in 'Unity.exe','Unity.DataStore.exe') {
            $pattern=if ($name -eq 'Unity.exe') {$projectPattern} else {$udsPattern}
            foreach ($item in Get-CimInstance Win32_Process -Filter "Name='$name'") {
                if (!$item.CommandLine -or $item.CommandLine.Replace('\','/') -notmatch $pattern) {continue}
                $owner=Get-Process -Id $item.ProcessId -ErrorAction SilentlyContinue
                if (!$owner -or $owner.HasExited) {continue}
                $active++
                if (!$owner.WaitForExit(90000)) {throw "Project still held by $name"}
            }
        }
        # Start the quiet interval again when a late worker appears.
        if ($active) {$quiet=0; $observed+=$active}
        if ($quiet -ge $samples) {break}
        Start-Sleep -Seconds 5
        $quiet++
    } while ($true)
    Write-Output "[ProjectRelease] state=$state observed=$observed quietSeconds=$($samples*5) elapsedMs=$($watch.ElapsedMilliseconds)"
}

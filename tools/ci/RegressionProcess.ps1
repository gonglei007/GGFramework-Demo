# Unity and its crash reporter can still hold a log after the editor exits.
# A diagnostic read must never prevent the watchdog from stopping a hung editor.
function Read-RegressionLog([string]$Path,[datetime]$Since=[datetime]::MinValue,[int]$Attempts=6) {
    for ($i=1; $i -le $Attempts; $i++) {
        if (![IO.File]::Exists($Path) -or [IO.File]::GetLastWriteTimeUtc($Path) -lt $Since) {return $null}
        try {
            $stream=[IO.File]::Open($Path,'Open','Read',([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
            try {
                $reader=[IO.StreamReader]::new($stream)
                try {return $reader.ReadToEnd()} finally {$reader.Dispose()}
            } finally {$stream.Dispose()}
        } catch [IO.IOException], [UnauthorizedAccessException] {
            if ($i -eq $Attempts) {
                Write-Warning "[LogRead] unavailable after $i attempts; retaining original process result"
                return $null
            }
            Start-Sleep -Milliseconds (150*$i)
        }
    }
}

# Cold-import watchdog only. Never grant additional execution time to a test or replay a build.
function Test-ImportShutdown([string]$Log,[datetime]$StartedUtc) {
    $text=Read-RegressionLog $Log $StartedUtc
    return [bool]($text -and (($text -split '\r?\n' | Select-Object -Last 61) -contains 'Batchmode quit successfully invoked - shutting down!'))
}

# Report the last identifiable activity, never paths or raw asset names.
# A native crash may leave the crash handler alive until the import deadline.
function Get-ImportFailurePhase([string]$Log,[datetime]$StartedUtc) {
    $text=Read-RegressionLog $Log $StartedUtc
    if ($null -eq $text) {return 'unknown'}
    $phase='unknown'
    switch -Regex ($text -split '\r?\n') {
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
    $text=Read-RegressionLog $Log
    if ($null -eq $text) {return 'pending'}
    foreach ($line in ($text -split '\r?\n')) {
        if ($line -match 'Worker process still running after shutdown timeout|Unity Data Store service shutdown timeout') {return 'timeout'}
        if ($line -match 'Lingering sessions upon destruction of worker manager') {$state='pending'}
        elseif ($state -eq 'pending' -and $line -match '^Unity Data Store service was successfully shut down') {$state='released'}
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

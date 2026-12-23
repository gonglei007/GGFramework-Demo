# The Actions runner appends the repository name twice. Unity's Mono API
# updater can still fail at 260 UTF-16 units even with Git longpaths enabled.
function Get-RunnerWorkspacePaths([string]$Drive) {
    $work="$Drive\work"
    $probe="$work\GGFramework-GGResource\GGFramework-GGResource\GGResource\Library\PackageCache\com.unity.visualscripting@f7fc8a0b602c\Editor\VisualScripting.Core\Dependencies\YamlDotNet\Unity.VisualScripting.YamlDotNet.dll"
    [pscustomobject]@{Work=$work; HostTemp="$Drive\host-temp"; UnityProbeLength=$probe.Length}
}

function New-RunnerDrive([string]$Directory) {
    $subst=Join-Path ([Environment]::SystemDirectory) 'subst.exe'
    # Serialize only selection and mapping, never checkout or Unity execution.
    $mutex=[Threading.Mutex]::new($false,'Local\GGFramework.RunnerDrive')
    $locked=$false
    try {
        try {$locked=$mutex.WaitOne(30000)} catch [Threading.AbandonedMutexException] {$locked=$true}
        if (!$locked) {throw 'Timed out waiting for Windows runner drive allocation'}
        $busy=[Environment]::GetLogicalDrives()
        foreach ($letter in 'Z'..'F') {
            $drive="$letter" + ':'
            if ("$drive\" -in $busy) {continue}
            & $subst $drive $Directory | Out-Null
            if ($LASTEXITCODE -eq 0) {return $drive}
        }
        throw 'Cannot map a Windows runner drive (F: through Z:). Check local mappings before registration.'
    } finally {
        if ($locked) {$mutex.ReleaseMutex()}
        $mutex.Dispose()
    }
}

function Invoke-WithRunnerWorkspace([string]$Instance, [scriptblock]$Run) {
    $directory=(Get-Item -LiteralPath $Instance -ErrorAction Stop).FullName
    # subst's console output loses non-ASCII paths on some Windows code pages.
    # Remove only our exact Unicode target, even if the letter was reassigned.
    if (!('GGFramework.RunnerDrive' -as [type])) {
        Add-Type -Namespace GGFramework -Name RunnerDrive -MemberDefinition @'
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        private static extern bool DefineDosDevice(uint flags, string device, string target);
        public static void Release(string drive, string path) {
            const uint RemoveDefinition = 2, ExactMatchOnRemove = 4;
            if (!DefineDosDevice(RemoveDefinition | ExactMatchOnRemove, drive, path))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
'@
    }
    $drive=New-RunnerDrive $directory
    try {
        $paths=Get-RunnerWorkspacePaths $drive
        if ($paths.UnityProbeLength -gt 240) {throw 'Unity workspace exceeds the short-path budget'}
        Write-Output "Runner drive: $drive -> $directory"
        & $Run $paths
    } finally {
        [GGFramework.RunnerDrive]::Release($drive,$directory)
        Write-Output "Runner drive $drive released."
    }
}

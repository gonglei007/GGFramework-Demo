"""Exercise the real launcher in preview mode, including on hosted Ubuntu CI."""
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest


LAUNCHER = Path(__file__).with_name('Start-OneShotRunner.ps1').resolve()


class RunnerPaths(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.base = Path(temp.name).resolve()

    def test_android_admission_runs_after_import_before_compilation(self):
        script = LAUNCHER.with_name('Invoke-AndroidRegression.ps1').read_text(encoding='utf-8-sig')
        hook = script.index('if ($BeforeBuild) { & $BeforeBuild }')
        self.assertLess(script.index('Initialize-DemoPackages.ps1'), hook)
        self.assertLess(hook, script.index('Start-Process -FilePath $unity'))

    def test_github_json_uses_utf8_and_restores_console(self):
        # A hidden Windows shell can inherit a legacy code page. Exercise the
        # native stdout pipe with an ellipsis directly before the closing quote.
        import sys
        command = r"""
        $ErrorActionPreference='Stop'
        . $env:LAUNCHER -ShowPaths -RunnerRoot $env:HOME | Out-Null
        function gh {
            & $env:TEST_PYTHON -c 'import sys; sys.stdout.buffer.write(sys.argv[1].encode("utf-8"))' $env:RESPONSE
        }
        [Console]::OutputEncoding=[Text.Encoding]::ASCII
        $run=Api 'test'
        if ($run.display_title -cne $env:TITLE -or $run.run_number -ne 203) {throw 'Corrupt title'}
        if ([Console]::OutputEncoding.CodePage -ne 20127) {throw 'Leaked encoding on success'}
        $env:RESPONSE='{'
        $failed=$false
        try {Api 'invalid'} catch {$failed=$true}
        if (!$failed -or [Console]::OutputEncoding.CodePage -ne 20127) {throw 'Invalid JSON or leaked encoding'}
        """
        title = '测试 runner workspace u…'
        result = subprocess.run(
            ['pwsh', '-NoProfile', '-NonInteractive', '-Command', command],
            env={**os.environ, 'LAUNCHER': str(LAUNCHER), 'TEST_PYTHON': sys.executable,
                 'HOME': str(self.base), 'USERPROFILE': str(self.base), 'TITLE': title,
                 'RESPONSE': json.dumps(dict(display_title=title, run_number=203), ensure_ascii=False)},
            cwd=self.base, capture_output=True, text=True, errors='replace', timeout=30)
        self.assertEqual(result.returncode, 0, result.stderr)


    def test_runtime_matrix_paths_do_not_alias_on_windows(self):
        script = LAUNCHER.parent.parent / 'runtime-matrix' / 'MatrixPaths.ps1'
        cmd = r"""
        $ErrorActionPreference='Stop'
        . $env:MATRIX_PATHS
        $hybrid=Get-MatrixPaths $env:WORK HybridCLR
        $none=Get-MatrixPaths $env:WORK None
        @($hybrid.Project,$none.Project,$hybrid.Native,$hybrid.UnityPackage,$hybrid.Il2Cpp) | ConvertTo-Json
        """
        paths = json.loads(subprocess.check_output(
            ['pwsh', '-NoProfile', '-NonInteractive', '-Command', cmd], text=True, timeout=30,
            env={**os.environ, 'MATRIX_PATHS': str(script), 'WORK': str(self.base)}))
        relative = [Path(path).relative_to(self.base).as_posix().casefold() for path in paths]
        self.assertEqual(len(set(relative)), 5)
        self.assertTrue(all(not x.startswith(y + '/') for x in relative for y in relative))

    def preview(self, args='', media='SSD', fail=False):
        # Storage cmdlets are Windows-only. Use an isolated profile for both platforms.
        command = r"""
        $ErrorActionPreference='Stop'
        function Get-Partition($DriveLetter) { 'partition' }
        function Get-Disk { process { 'disk' } }
        function Get-PhysicalDisk { process {
            if ($env:MEDIA -eq 'unavailable') { throw 'Storage unavailable' }
            [pscustomobject]@{MediaType=$env:MEDIA}
        } }
        function gh { throw 'Preview must not contact GitHub' }
        & $env:LAUNCHER -ShowPaths """ + args + ' | ConvertTo-Json -Compress'
        result = subprocess.run(
            ['pwsh', '-NoProfile', '-NonInteractive', '-Command', command],
            env={**os.environ, 'LAUNCHER': str(LAUNCHER), 'MEDIA': media,
                 'HOME': str(self.base), 'USERPROFILE': str(self.base),
                 'LOCALAPPDATA': str(self.base), 'UPM_CACHE_ROOT': 'stale-cache'},
            cwd=self.base, capture_output=True, text=True, encoding='utf-8', timeout=30)
        if fail:
            self.assertNotEqual(result.returncode, 0)
            self.assertIn('-RunnerRoot', result.stderr)
            return
        self.assertEqual(result.returncode, 0, result.stderr)
        data = json.loads(result.stdout)
        self.assertEqual(data['Work'], r'?:\work')
        self.assertEqual(data['HostTemp'], r'?:\host-temp')
        self.assertEqual(data['UnityProbeLength'], 213)
        return Path(data['RunnerRoot']), Path(data['UpmCacheRoot'])

    def test_demo_editor_suppresses_mobile_auto_import_only_for_child(self):
        runner = LAUNCHER.with_name('RegressionProcess.ps1')
        command = r"""
        $ErrorActionPreference = 'Stop'
        $tree = [System.Management.Automation.Language.Parser]::ParseFile($env:RUNNER, [ref]$null, [ref]$null)
        $fn = $tree.Find({param($a) $a -is [System.Management.Automation.Language.FunctionDefinitionAst] -and
            $a.Name -eq 'Start-RegressionProcess'}, $true)
        . ([scriptblock]::Create($fn.Extent.Text))
        function Start-Process($FilePath,$WindowStyle,[switch]$PassThru,$ArgumentList) {
            if ($env:UNITY_THISISABUILDMACHINE -ne $expected) { throw 'wrong child environment' }
            if ($FilePath -eq 'fail') { throw 'launch failed' }
            if ($ArgumentList.Count -ne 2 -or $WindowStyle -ne 'Hidden' -or !$PassThru) {throw 'launch arguments'}
            return 42
        }
        foreach ($old in @($null, 'existing')) {
            $env:UNITY_THISISABUILDMACHINE = $old
            foreach ($demoEditor in $true,$false) {
                $expected = if ($demoEditor) { '1' } else { $old }
                if ((Start-RegressionProcess 'ok' @('a','b c') $demoEditor) -ne 42) { throw 'missing process' }
                if ($env:UNITY_THISISABUILDMACHINE -ne $old) {throw 'leaked to parent'}
                try {Start-RegressionProcess 'fail' @('a') $demoEditor; throw 'failure swallowed'}
                catch {if ($_.Exception.Message -ne 'launch failed') {throw}}
                if ($env:UNITY_THISISABUILDMACHINE -ne $old) {throw 'leaked after failure'}
            }
        }
        Write-Output 'Child environment restored'
        """
        subprocess.run(['pwsh', '-NoProfile', '-Command', command], check=True,
                       env={**os.environ, 'RUNNER': str(runner)})

    @unittest.skipUnless(os.name == 'nt', 'Windows file sharing')
    def test_endurance_excludes_ci_across_processes(self):
        subprocess.run(['pwsh', '-NoProfile', '-File', str(LAUNCHER.with_name('Test-UnityBuildSlot.ps1'))],
                       check=True, timeout=120)

    def test_import_scopes_git_buffer_and_restores_parent(self):
        runner = LAUNCHER.with_name('RegressionProcess.ps1')
        command = r"""
        $ErrorActionPreference = 'Stop'
        . $env:RUNNER
        $env:GIT_CONFIG_COUNT = '1'
        $env:GIT_CONFIG_KEY_0 = 'core.ignorecase'
        $env:GIT_CONFIG_VALUE_0 = 'true'
        $env:GIT_CONFIG_KEY_1 = 'unused'
        $env:GIT_CONFIG_VALUE_1 = 'parent'
        function Start-Process($FilePath,$WindowStyle,[switch]$PassThru,$ArgumentList) {
            if ($env:GIT_CONFIG_COUNT -ne '2' -or $env:GIT_CONFIG_KEY_1 -ne 'http.postBuffer' -or
                $env:GIT_CONFIG_VALUE_1 -ne '1048576' -or $env:GIT_CONFIG_VALUE_0 -ne 'true') {
                throw 'Wrong UPM child config'
            }
            if ($FilePath -eq 'fail') { throw 'launch failed' }
        }
        foreach ($editor in @($true,$false)) {
            foreach ($exe in @('ok','fail')) {
                try {
                    Start-RegressionProcess $exe @() $editor -PackageImport
                    if ($exe -eq 'fail') {throw 'Launch failure swallowed'}
                }
                catch { if ($_.Exception.Message -ne 'launch failed') { throw } }
                if ($env:GIT_CONFIG_COUNT -ne '1' -or $env:GIT_CONFIG_KEY_1 -ne 'unused' -or
                    $env:GIT_CONFIG_VALUE_1 -ne 'parent' -or $env:GIT_CONFIG_KEY_0 -ne 'core.ignorecase') {
                    throw 'UPM config leaked'
                }
            }
        }
        Write-Output 'UPM config restored'
        """
        subprocess.run(['pwsh', '-NoProfile', '-Command', command], check=True,
                       env={**os.environ, 'RUNNER': str(runner)})

    def test_star_flight_uses_demo_environment_only_for_editor(self):
        runner = LAUNCHER.with_name('Invoke-StarFlightRegression.ps1')
        command = r"""
        $ErrorActionPreference = 'Stop'
        $tree = [System.Management.Automation.Language.Parser]::ParseFile($env:RUNNER, [ref]$null, [ref]$null)
        $fn = $tree.Find({param($a) $a -is [System.Management.Automation.Language.FunctionDefinitionAst] -and
            $a.Name -eq 'Invoke-StarProcess'}, $true)
        . ([scriptblock]::Create($fn.Extent.Text))
        $editor = 'Unity.exe'
        $env:UNITY_THISISABUILDMACHINE = 'parent'
        . (Join-Path (Split-Path $env:RUNNER) 'RegressionProcess.ps1')
        function Start-Process($FilePath, $ArgumentList, $WindowStyle, [switch]$PassThru) {
            if ($env:UNITY_THISISABUILDMACHINE -cne $expected) { throw 'Wrong Star Flight child environment' }
            $proc = [pscustomobject]@{Id=42; ExitCode=0}
            $proc | Add-Member ScriptMethod WaitForExit { return $true }
            return $proc
        }
        function Wait-UnityProjectRelease {}
        foreach ($exe in @($editor, 'GGFrameworkDemo.exe')) {
            $expected = if ($exe -eq $editor) {'1'} else {'parent'}
            if ((Invoke-StarProcess $exe 'run.log' @('-test')) -ne 42) { throw 'Missing Star Flight process' }
            if ($env:UNITY_THISISABUILDMACHINE -cne 'parent') { throw 'Leaked to Star Flight parent' }
        }
        """
        subprocess.run(['pwsh', '-NoProfile', '-Command', command], check=True,
                       env={**os.environ, 'RUNNER': str(runner)})

    def test_editor_teardown_waits_for_owned_workers_and_lingering_state(self):
        runner = LAUNCHER.with_name('Invoke-UnityRegression.ps1')
        # Load just the teardown function. No Unity instance or real process is touched.
        command = r"""
        $ErrorActionPreference = 'Stop'
        $tree = [System.Management.Automation.Language.Parser]::ParseFile($env:RUNNER, [ref]$null, [ref]$null)
        $fn = $tree.Find({param($a) $a -is [System.Management.Automation.Language.FunctionDefinitionAst] -and
            $a.Name -eq 'Complete-EditorChildren'}, $true)
        . ([scriptblock]::Create($fn.Extent.Text))
        . (Join-Path (Split-Path $env:RUNNER) 'RegressionProcess.ps1')
        $UnityEditor = $env:RUNNER
        $project = Join-Path $PWD 'host project'
        $now = [DateTimeOffset]::UtcNow
        function Get-CimInstance($Filter) {
            if ($Filter -eq "Name='Unity.exe'") {
                [pscustomobject]@{ProcessId=11;CommandLine=('-projectPath "' + $project + '-other"')}
                return
            }
            if ($Filter -eq "Name='Unity.DataStore.exe'") {
                $log = Join-Path $project 'Logs/UDS-Service.log'
                if ($script:late -gt 0) {
                    $script:late--
                    [pscustomobject]@{ProcessId=5;CommandLine=('--uds-log-file "' + $log + '" --other')}
                }
                [pscustomobject]@{ProcessId=6;CommandLine=('--uds-log-file "' + $log + '.bak"')}
                [pscustomobject]@{ProcessId=7;CommandLine='--uds-log-file another/Logs/UDS-Service.log'}
                return
            }
            if ($Filter -ne 'ParentProcessId=73') { throw 'Expected an editor-scoped query' }
            foreach ($id in 12..13) {
                [pscustomobject]@{Name='dotnet.exe';ProcessId=$id;ExecutablePath=$UnityEditor
                    CreationDate=$now.UtcDateTime
                    CommandLine=if ($id -eq 12) {'dotnet "C:\a\VBCSCompiler.dll" -shutdown'} else {'dotnet C:\a\VBCSCompiler.dll'}}
            }
            foreach ($id in 1..5) {
                [pscustomobject]@{
                    Name = if ($id -eq 2) { 'Unity.DataStore.exe' } elseif ($id -eq 5) { 'UnityAutoQuitter.exe' } else { 'Unity.exe' }
                    CommandLine = if ($id -eq 3) { 'OtherEditor' } else { '-name AssetImportWorkerHW0' }
                    ProcessId = if ($id -eq 5) { 8 } else { $id }
                    ExecutablePath = $UnityEditor
                    CreationDate = if ($id -eq 4) { $now.UtcDateTime.AddHours(-1) } else { $now.UtcDateTime }
                }
            }
        }
        $script:late = 2
        $script:events = @()
        function Get-Process($Id) {
            $p = [pscustomobject]@{Child=$Id}
            $p | Add-Member -MemberType ScriptMethod -Name WaitForExit -Value {
                param($ms)
                $script:events += "wait-$($this.Child)"
                if ($this.Child -eq 8) { return $ms -eq 80000 }
                return $true
            }
            return $p
        }
        function Start-Sleep($Seconds) { $script:events += "settle-$Seconds" }
        Set-Content -LiteralPath 'editor.log' -Value 'Editor closed'
        Complete-EditorChildren 73 $now $now 'editor.log' | Out-Null
        Set-Content -LiteralPath 'editor.log' -Value 'Worker process still running after shutdown timeout'
        Complete-EditorChildren 73 $now $now 'editor.log' | Out-Null
        $notice='Lingering sessions upon destruction of worker manager'
        $closed='Unity Data Store service was successfully shut down'
        Set-Content editor.log -Value @($notice,$closed)
        if ((Get-UnityExitState 'editor.log') -ne 'released') {throw 'Ordered release'}
        Complete-EditorChildren 73 $now $now 'editor.log' | Out-Null
        Set-Content editor.log -Value @($closed,$notice)
        if ((Get-UnityExitState 'editor.log') -ne 'pending') {throw 'Out of order'}
        Set-Content editor.log -Value @($notice,'Unity Data Store service shutdown timeout',$closed)
        if ((Get-UnityExitState 'editor.log') -ne 'timeout') {throw 'Timeout masked'}
        $base='wait-12,wait-1,wait-2,wait-8,wait-8'
        $expected=$base+',wait-5,settle-5,wait-5,settle-5,'+$base+(',settle-5'*6)+','+$base+',settle-5'
        if (($script:events -join ',') -ne $expected) { throw "Unexpected teardown $script:events" }
        """
        check = subprocess.run(['pwsh', '-NoProfile', '-NonInteractive', '-Command', command],
                               env={**os.environ, 'RUNNER': str(runner)}, cwd=self.base,
                               capture_output=True, text=True, errors='replace', timeout=30)
        self.assertEqual(check.returncode, 0, check.stderr)

    def test_import_exit_grace_only_for_fresh_shutdown(self):
        command = r"""
        $ErrorActionPreference='Stop'
        . $env:RUNNER
        $start=[DateTime]::UtcNow.AddSeconds(-10)
        if (Test-ImportShutdown 'missing.log' $start) {throw 'Missing'}
        Set-Content 'import.log' 'Asset Pipeline Refresh'
        if (Test-ImportShutdown 'import.log' $start) {throw 'Still compiling'}
        Add-Content 'import.log' 'Batchmode quit successfully invoked - shutting down!'
        if (!(Test-ImportShutdown 'import.log' $start)) {throw 'No shutdown grace'}
        if (Test-ImportShutdown 'import.log' $start.AddMinutes(1)) {throw 'Stale'}
        if ((Get-ImportFailurePhase 'missing.log' $start) -ne 'unknown') {throw 'Missing import'}
        Set-Content 'trace.log' @('[Package Manager] Resolving', 'Starting: C:\a b\bee_backend.exe --ipc')
        if ((Get-ImportFailurePhase 'trace.log' $start) -ne 'bee') {throw 'Compiling'}
        Add-Content 'trace.log' 'ExitCode: 0 Duration: 44s'
        if ((Get-ImportFailurePhase 'trace.log' $start) -ne 'bee-exited') {throw 'Exited Bee'}
        Add-Content 'trace.log' 'Importing asset with importer (FBXImporter)'
        if ((Get-ImportFailurePhase 'trace.log' $start) -ne 'assets') {throw 'Assets'}
        Add-Content 'trace.log' @('Crash!!!', 'Stack trace', 'ExitCode: 1')
        if ((Get-ImportFailurePhase 'trace.log' $start) -ne 'native-crash') {throw 'Crash masked by timeout'}
        if ((Get-ImportFailurePhase 'trace.log' $start.AddMinutes(1)) -ne 'unknown') {throw 'Stale crash'}
        if ((Get-ImportFailurePhase 'import.log' $start) -ne 'shutdown') {throw 'Incorrect shutdown'}
        """
        runner = LAUNCHER.with_name('RegressionProcess.ps1')
        subprocess.run(['pwsh', '-NoProfile', '-NonInteractive', '-Command', command],
                       env={**os.environ, 'RUNNER': str(runner)}, cwd=self.base, check=True, timeout=30)

    def test_ssd_defaults_and_preview_does_not_create_directories(self):
        root = self.base / '.ggci'
        self.assertEqual(self.preview(), (root, root / 'upm-cache'))
        self.assertFalse(root.exists())

    def test_configured_storage_and_no_system_drive_fallback(self):
        root = self.base / 'ci storage'
        config = self.base / '.ggci-location.json'
        config.write_text(json.dumps(dict(runnerRoot=str(root), cleanupAfterArchive=True)))
        self.preview(media='unavailable', fail=True)
        (root / 'archives').mkdir(parents=True)
        (root / 'upm-cache').mkdir()
        self.assertEqual(self.preview(media='unavailable'), (root, root / 'upm-cache'))
        for args in ("-RunnerRoot './explicit'", "-UpmCacheRoot './cache'",
                     "-RunnerRoot './explicit' -UpmCacheRoot './cache'"):
            self.assertEqual(self.preview(args), (root, root / 'upm-cache'))
        (root / 'archives').rmdir()
        self.preview("-RunnerRoot './explicit'", fail=True)

    def test_manual_storage_and_environment_restoration(self):
        root = self.base / 'ci storage'
        (root / 'upm-cache').mkdir(parents=True)
        (root / 'archives').mkdir()
        gradle = self.base / 'gradle home'
        gradle.mkdir()
        (self.base / '.ggci-location.json').write_text(json.dumps(dict(
            runnerRoot=str(root), cleanupAfterArchive=True, gradleUserHome=str(gradle))))
        command = r"""
        $ErrorActionPreference='Stop'
        . (Join-Path (Split-Path $env:LAUNCHER) 'RunnerStorage.ps1')
        $policy=Get-RunnerStorage
        $old=Enter-RegressionStorage $policy
        try {
            if ($policy.ArchiveRoot -ne (Join-Path $HOME 'ci storage/archives') -or
                $env:UPM_CACHE_ROOT -ne (Join-Path $HOME 'ci storage/upm-cache') -or
                $env:GRADLE_USER_HOME -ne (Join-Path $HOME 'gradle home') -or
                $env:TEMP -ne (Join-Path $HOME 'ci storage/host-temp') -or $env:TEMP -ne $env:TMP) {
                throw 'Unexpected storage'
            }
        } finally {Exit-RegressionStorage $old}
        if ($env:UPM_CACHE_ROOT -ne 'stale' -or $env:GRADLE_USER_HOME -ne 'old') {throw 'Environment leaked'}
        """
        subprocess.run(['pwsh', '-NoProfile', '-NonInteractive', '-Command', command],
                       env={**os.environ, 'LAUNCHER': str(LAUNCHER), 'GITHUB_ACTIONS': 'false',
                            'HOME': str(self.base), 'USERPROFILE': str(self.base),
                            'UPM_CACHE_ROOT': 'stale', 'GRADLE_USER_HOME': 'old'},
                       cwd=self.base, check=True, timeout=30)

    def test_custom_root_does_not_require_storage_cmdlets(self):
        root = self.base / 'work area'
        self.assertEqual(self.preview("-RunnerRoot './work area'", 'unavailable'),
                         (root, root / 'upm-cache'))

    def test_long_root_does_not_increase_unity_path(self):
        # The old layout reproduced a 260-character YamlDotNet path on the SSD.
        folder = 'runner ' + 'x' * 80
        root = self.base / folder
        self.assertEqual(self.preview(f"-RunnerRoot './{folder}'"), (root, root / 'upm-cache'))
        self.assertFalse(root.exists())

    @unittest.skipUnless(os.name == 'nt', 'Windows drive mappings')
    def test_job_validates_mapping_and_archive_before_import(self):
        first = self.base / '123-2-123456abcdef'
        (first / 'work').mkdir(parents=True)
        command = r"""
        $ErrorActionPreference='Stop'
        . (Join-Path (Split-Path $env:LAUNCHER) 'RunnerWorkspace.ps1')
        . (Join-Path (Split-Path $env:LAUNCHER) 'RunnerStorage.ps1')
        $policy=[pscustomobject]@{RunnerRoot=(Split-Path $env:FIRST);UpmCacheRoot='cache';GradleUserHome='gradle';ArchiveRoot='archive'}
        Invoke-WithRunnerWorkspace $env:FIRST {
            param($paths)
            $env:GITHUB_ACTIONS='true'
            $env:GITHUB_RUN_ID='123'
            $env:GITHUB_RUN_ATTEMPT='2'
            $env:GITHUB_WORKSPACE=Join-Path $paths.Work 'demo/demo'
            $env:RUNNER_TEMP=Join-Path $paths.Work '_temp'
            $env:TEMP=$env:TMP=$paths.HostTemp
            $env:GGFRAMEWORK_ARCHIVE_ROOT='archive'
            $env:UPM_CACHE_ROOT='cache'
            $env:GRADLE_USER_HOME='gradle'
            Enter-RegressionStorage $policy
            foreach ($name in 'GGFRAMEWORK_ARCHIVE_ROOT','UPM_CACHE_ROOT','GRADLE_USER_HOME','TEMP','GITHUB_RUN_ATTEMPT','RUNNER_TEMP') {
                $old=[Environment]::GetEnvironmentVariable($name)
                [Environment]::SetEnvironmentVariable($name,'wrong')
                $failed=$false
                try {Enter-RegressionStorage $policy} catch {$failed=$true}
                if (!$failed) {throw "Accepted invalid $name"}
                [Environment]::SetEnvironmentVariable($name,$old)
            }
        }
        """
        subprocess.run(['pwsh', '-NoProfile', '-NonInteractive', '-Command', command],
                       env={**os.environ, 'LAUNCHER': str(LAUNCHER), 'FIRST': str(first)},
                       check=True, timeout=30)

    @unittest.skipUnless(os.name == 'nt', 'Windows drive mappings')
    def test_concurrent_workspaces_and_failure_cleanup(self):
        first, second = self.base / '首轮 job', self.base / 'second job'
        first.mkdir()
        second.mkdir()
        command = r"""
        $ErrorActionPreference='Stop'
        . (Join-Path (Split-Path $env:LAUNCHER) 'RunnerWorkspace.ps1')
        Invoke-WithRunnerWorkspace $env:FIRST {
            param($outer)
            [IO.Directory]::CreateDirectory($outer.Work) | Out-Null
            [IO.File]::WriteAllText((Join-Path $outer.Work 'probe'), 'first')
            if ((Get-Content (Join-Path $env:FIRST 'work/probe')) -ne 'first') {throw 'Wrong physical root'}
            try {
                [GGFramework.RunnerDrive]::Release($outer.Work.Substring(0,2),$env:SECOND)
                throw 'Wrong target was accepted'
            } catch [System.Management.Automation.MethodInvocationException] {
                if (!(Test-Path (Join-Path $outer.Work 'probe'))) {throw 'Wrong target removed a valid drive'}
            }
            $outer.Work | Set-Content (Join-Path $env:FIRST 'drive')
            try {
                Invoke-WithRunnerWorkspace $env:SECOND {
                    param($inner)
                    if ($outer.Work -eq $inner.Work) {throw 'Reused active drive'}
                    [IO.Directory]::CreateDirectory($inner.Work) | Out-Null
                    $inner.Work | Set-Content (Join-Path $env:SECOND 'drive')
                    throw 'Simulated job failure'
                }
                throw 'Expected job failure'
            } catch {
                if ($_.Exception.Message -ne 'Simulated job failure') {throw}
            }
            $released=Get-Content (Join-Path $env:SECOND 'drive')
            if (Test-Path $released) {throw 'Failed job left a mapped drive'}
            if (!(Test-Path (Join-Path $outer.Work 'probe'))) {throw 'Removed a different drive'}
        }
        if (Test-Path (Get-Content (Join-Path $env:FIRST 'drive'))) {throw 'Drive not released'}
        """
        subprocess.run(['pwsh', '-NoProfile', '-NonInteractive', '-Command', command],
                       env={**os.environ, 'LAUNCHER': str(LAUNCHER), 'FIRST': str(first), 'SECOND': str(second)},
                       check=True, timeout=30)
        self.assertEqual((first / 'work' / 'probe').read_text(), 'first')

    def test_cache_override(self):
        cache = self.base / 'cache dir'
        self.assertEqual(self.preview("-UpmCacheRoot './cache dir'"),
                         (self.base / '.ggci', cache))
        self.assertEqual(self.preview("-RunnerRoot './work' -UpmCacheRoot './cache dir'", 'HDD'),
                         (self.base / 'work', cache))

    def test_unverified_drives_require_an_explicit_root(self):
        for media in ('HDD', 'Unspecified', 'unavailable'):
            with self.subTest(media=media):
                self.preview(media=media, fail=True)

    def test_redirected_cache_is_not_automatically_selected(self):
        root = self.base / '.ggci'
        root.mkdir()
        target = self.base / 'elsewhere'
        target.mkdir()
        link = root / 'upm-cache'
        if os.name == 'nt':
            subprocess.run(['pwsh', '-NoProfile', '-Command',
                            "New-Item -ItemType Junction -Path .ggci/upm-cache -Target (Resolve-Path ./elsewhere).Path"],
                           cwd=self.base, check=True, capture_output=True)
        else:
            link.symlink_to(target, target_is_directory=True)
        self.preview(fail=True)
        self.assertEqual(self.preview("-UpmCacheRoot './cache'"), (root, self.base / 'cache'))

    def test_audio_and_data_runner_scope(self):
        # Check the actual parameter constraint without registering a runner.
        command = """
        $ErrorActionPreference='Stop'
        $attributes=(Get-Command $env:LAUNCHER).Parameters['Repository'].Attributes
        $rule=($attributes | Where-Object { $_ -is [System.Management.Automation.ValidatePatternAttribute] }).RegexPattern
        if (!$rule -or 'gonglei007/GGFramework-GGAudio' -notmatch $rule -or
            'other/GGFramework-GGAudio' -match $rule -or
            'gonglei007/GGFramework-GGData' -notmatch $rule -or
            'other/GGFramework-GGData' -match $rule -or
            'gonglei007/GGFramework-GGData-fork' -match $rule -or
            'gonglei007/GGFramework-GGAudio-fork' -match $rule) { throw 'Unexpected runner scope' }
        """
        subprocess.run(['pwsh', '-NoProfile', '-NonInteractive', '-Command', command],
                       env={**os.environ, 'LAUNCHER': str(LAUNCHER)}, check=True, timeout=30)

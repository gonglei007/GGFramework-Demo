"""Additional Editor smoke probe, only for an isolated checkout. Never modifies a package."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
from project_release import wait_for_release

PROTECTION = r'''
            string cross = Environment.GetEnvironmentVariable("GG_UPGRADE_TEST_ROOT");
            string phase = Environment.GetEnvironmentVariable("GG_UPGRADE_PHASE");
            string PolicyPath(string name) => Path.Combine(cross, name + ".json");
            HotUpdateManager<RewardContent> Persistent(string name, ReleaseProtection config) =>
                new HotUpdateManager<RewardContent>(Path.Combine(cross, name), "1.2.3",
                    new[] { "table", "bundle", "asset" },
                    (view, _) => Task.FromResult(RewardContent.Open(view)), null, config, _ => {});
            if (phase == "baseline" || phase == "upgrade")
            {
                string name = phase == "baseline" ? "trial" : "withdrawal";
                File.WriteAllText(PolicyPath(name), JsonUtility.ToJson(policy));
                using var seed = Persistent(name, policy);
                await Install(seed, a);
                if (!seed.Active.Runtime.Matches(1)) throw new InvalidDataException("seed v1");
                seed.ConfirmHealthy();
                await Install(seed, b);
                if (!seed.Active.Runtime.Matches(2)) throw new InvalidDataException("seed v2");
                if (phase == "upgrade")
                {
                    seed.ConfirmHealthy();
                    await Install(seed, Grant("v1", 3, new[] { "v2" }));
                    if (!seed.Active.Runtime.Matches(1)) throw new InvalidDataException("withdraw v2");
                    seed.ConfirmHealthy();
                }
                // Leave the baseline v2 unconfirmed across actual Unity process exit.
            }
            if (phase != "baseline")
            {
                var saved = JsonUtility.FromJson<ReleaseProtection>(File.ReadAllText(PolicyPath("trial")));
                using var trialState = Persistent("trial", saved);
                int expected = phase == "upgrade" ? 2 : 1;
                if (!await trialState.RestoreAsync(token) || !trialState.Active.Runtime.Matches(expected))
                    throw new InvalidDataException("Unexpected unconfirmed trial after " + phase);
                if (expected == 1) trialState.ConfirmHealthy();
            }
            if (phase != "baseline" && phase != "upgrade")
            {
                var saved = JsonUtility.FromJson<ReleaseProtection>(File.ReadAllText(PolicyPath("withdrawal")));
                using var prior = Persistent("withdrawal", saved);
                if (!await prior.RestoreAsync(token) || !prior.Active.Runtime.Matches(1) ||
                    await prior.RollbackAsync(token) || !prior.Active.Runtime.Matches(1))
                    throw new InvalidDataException("Old code selected a withdrawn release");
                prior.ConfirmHealthy();
            }
            File.WriteAllText(Path.Combine(cross, phase + ".state"), phase);
'''
DOWNLOAD = r'''
            string cross = Environment.GetEnvironmentVariable("GG_UPGRADE_TEST_ROOT");
            string phase = Environment.GetEnvironmentVariable("GG_UPGRADE_PHASE");
            if (phase == "baseline" || phase == "upgrade")
            {
                using var source = new TransferOrigin { Mode = phase == "baseline" ? "drop" : "resume-only" };
                source.Publish("v1", source.Group("bundle", "v1", new Dictionary<string, byte[]> { ["main"] = big }));
                using var client = new HotUpdateManager<DownloadRuntime>(Path.Combine(cross, "interrupted"), "1.2.3",
                    new[] { "bundle" }, (_, __) => Task.FromResult(new DownloadRuntime()));
                if (phase == "baseline")
                {
                    if (!await Fails(client.UpdateAsync(source.Endpoint, noRetry, token)) || client.Active != null)
                        throw new InvalidDataException("Partial file became active");
                }
                else
                {
                    if (await client.UpdateAsync(source.Endpoint, noRetry, token) != UpdateStatus.Installed ||
                        source.LastRange != "bytes=131072-" ||
                        !File.ReadAllBytes(Path.Combine(client.Active.Files.DirectoryFor("bundle"), "main")).SequenceEqual(big))
                        throw new InvalidDataException("Cross-process Range recovery failed");
                }
                File.WriteAllText(Path.Combine(cross, phase + ".download"), phase);
            }
'''


def run(project, editor, root, phase, revision):
    if not (project / "Library/ScriptAssemblies").is_dir():
        raise ValueError("Run sample-bundles on the isolated project first")
    if subprocess.check_output(["git", "-C", project, "rev-parse", "HEAD"], text=True).strip() != revision:
        raise ValueError("Unexpected checkout")
    lock = project / "Packages/packages-lock.json"
    before = lock.read_bytes()
    pin = json.loads(before)["dependencies"]["com.gonglei.ggframework.gghotupdate"]["hash"]
    directory = project / "Assets/FrameworkShowcase/HotUpdate"
    hooks = {
        "Protection": ('string a = Grant("v1", 1), b = Grant("v2", 2);', PROTECTION),
        "Downloads": ('foreach (string mode in new[] { "drop", "ignore", "invalid-range" })', DOWNLOAD),
    }
    originals = {}
    output = root / phase
    output.mkdir(parents=True)
    report = project / "Logs/showcase-smoke-results.txt"
    previous = report.stat().st_mtime_ns if report.exists() else None
    env = dict(os.environ, GG_UPGRADE_TEST_ROOT=str(root), GG_UPGRADE_PHASE=phase)
    try:
        # The original test server drops its first request on every fresh process.
        # Let a fresh recovery server serve the first valid Range immediately.
        server = directory / "TransferOrigin.cs"
        src = server.read_bytes()
        branch = b'else if (Mode == "drop" && range =='
        if src.count(branch) != 1:
            raise ValueError("Unexpected Range fixture")
        patched = src.replace(branch, b'else if ((Mode == "drop" || Mode == "resume-only") && range ==')
        originals[server] = (src, patched)
        server.write_bytes(patched)
        for name, (marker, hook) in hooks.items():
            p = directory / f"ReleaseExercise.{name}.cs"
            src = p.read_bytes()
            if src.count(marker.encode()) != 1 or b'GG_UPGRADE_TEST_ROOT' in src:
                raise ValueError(f"Unexpected fixture {p}")
            code = (marker + hook if name == "Protection" else hook + marker).encode()
            patched = src.replace(marker.encode(), code)
            originals[p] = (src, patched)
            p.write_bytes(patched)
        result = subprocess.run([editor, "-batchmode", "-job-worker-count", "2", "-projectPath", project,
                                 "-logFile", output / "smoke.log", "-executeMethod",
                                 "GGFramework.Demo.Editor.ShowcaseTools.RunSmokeTests"], env=env, timeout=1800)
        result.check_returncode()
        wait_for_release(project, output / "smoke.log")
        if report.stat().st_mtime_ns == previous or before != lock.read_bytes():
            raise RuntimeError("Stale report or changed dependency lock")
        for kind in (["state", "download"] if phase in ("baseline", "upgrade") else ["state"]):
            if (root / f"{phase}.{kind}").read_text() != phase:
                raise RuntimeError("Missing cross-version evidence")
        checks = report.read_text(encoding="utf-8-sig").splitlines()
        if not checks or checks[0] != "SUCCESS" or not any("without trying another mirror" in line for line in checks):
            raise RuntimeError("Missing mirror coverage")
        evidence = dict(stage=phase, revision=revision, hotUpdate=pin,
                        reportSha256=hashlib.sha256(report.read_bytes()).hexdigest(),
                        mirrors=[line for line in checks if "PASS:" in line and "mirror" in line.lower()],
                        trial={"baseline":"unconfirmed v2","upgrade":"v2 retry"}.get(phase, "healthy v1"),
                        withdrawal={"baseline":"not issued","upgrade":"v2 withdrawn"}.get(phase, "v1 only"),
                        transfer={"baseline":"interrupted","upgrade":"verified bytes=131072-"}.get(phase))
        (output / "verified.json").write_text(json.dumps(evidence, indent=2), encoding="utf-8")
        print(phase, pin, "PASS")
    finally:
        for p, (src, patched) in originals.items():
            if p.read_bytes() != patched:
                raise RuntimeError(f"Concurrent change to {p}")
            p.write_bytes(src)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--isolated-project", type=Path, required=True)
    parser.add_argument("--editor", type=Path, required=True)
    parser.add_argument("--storage", type=Path, required=True)
    parser.add_argument("--phase", choices=("baseline", "upgrade", "rollback", "reupgrade", "current"), required=True)
    parser.add_argument("--revision", required=True)
    args = parser.parse_args()
    run(args.isolated_project.resolve(), args.editor, args.storage.resolve(), args.phase, args.revision)

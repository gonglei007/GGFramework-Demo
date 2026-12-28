#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using GGFramework.GGResource;
using GGFramework.GGResource.Groups;
using UnityEngine;
using Object = UnityEngine.Object;
using LeaseGroups = GGFramework.GGResource.Groups.ResourceGroups<
    GGFramework.GGResource.Groups.ResourceTag,
    GGFramework.GGResource.Groups.GroupResourceRequest<GGFramework.GGResource.Groups.ResourceTag>,
    GGFramework.GGResource.Groups.GroupResource>;

namespace GGFramework.Demo
{
    public sealed class LeasePlayer : MonoBehaviour
    {
        const string Group = "map";
        const string Key = "group-shared";
        const ResourceTag Tag = ResourceTag.Other;
        const string Bundle = FrameworkShowcase.GroupBundle;
        const string Dependency = FrameworkShowcase.GroupDependency;
        const string Payload = "Shared UI configuration owned by both Lobby and Room.";

        [Serializable]
        sealed class Trial
        {
            public string first, order = "";
            public int reads, cancelled, obsolete, oldDone, done, map, quest;
            public int holds, remaining, finalHolds, entries;
            public bool pending, shared, oldGone, current, survivor, copyGone, originalAlive, unloaded;
        }

        [Serializable]
        sealed class Trace
        {
            public string run, unity, graphics;
            public List<Trial> trials = new List<Trial>();
        }

        Trial trial;
        AssetBundle bundle;
        TextAsset obsolete, original;
        bool publishOld, oldDelivered;

        // Delay delivery, not Unity's I/O. Both requests read the packaged asset.
        IEnumerator Read(string path, string key, Action<Object> loaded, Action<Exception> done)
        {
            if (path != Bundle || key != Key) throw new InvalidOperationException("Unexpected selector");
            bool old = ++trial.reads == 1;
            var request = bundle.LoadAssetAsync<TextAsset>(FrameworkShowcase.GroupBundleAssets[0]);
            yield return request;
            var asset = (TextAsset)request.asset;
            if (asset.text.Trim() != Payload) throw new InvalidDataException("Unexpected shared payload");
            var copy = new TextAsset(asset.text) { name = key };
            if (old)
            {
                obsolete = copy;
                trial.order += "R";
                while (!publishOld) yield return null;
                trial.order += "L";
            }
            else
            {
                original = asset;
                trial.order += "N";
            }
            loaded(copy);
            done(null);
            if (old) oldDelivered = true;
        }

        static void Begin(LeaseGroups groups, Action<Exception> done)
        {
            groups.Add(Group, new GroupResourceRequest<ResourceTag>(Key, Tag, Bundle, 0));
            groups.Start(Group, null, done);
        }

        IEnumerator Exercise(bool mapFirst)
        {
            trial = new Trial { first = mapFirst ? "map" : "quest" };
            publishOld = oldDelivered = false;
            obsolete = original = null;
            string folder = Path.Combine(ShowcaseFiles.Root, "ShowcaseBundles");
            using var backend = new NativeBundleLoader(new Uri(Path.GetFullPath(folder) + Path.DirectorySeparatorChar));
            yield return backend.Load(Bundle, new[] { Dependency });
            bundle = backend.GetLoadedBundle(Bundle);
            var dependency = backend.GetLoadedBundle(Dependency);
            if (!bundle || !dependency) throw new IOException("Missing sample bundles");

            using var groups = new LeaseGroups((path, key, loaded, done) => StartCoroutine(Read(path, key, loaded, done)),
                (path, key, asset) => new GroupResource(path, key, asset), ownsLoadedAssets: true);
            var old = groups.AcquireAsset(Group, Tag, Key, _ => trial.obsolete++);
            Begin(groups, error => trial.oldDone++);
            yield return new WaitUntil(() => obsolete != null);
            groups.Clear(Group);
            trial.order += "C";

            TextAsset map = null, quest = null;
            var a = groups.AcquireAsset(Group, Tag, Key, asset => { map = (TextAsset)asset; trial.map++; });
            var cancel = groups.AcquireAsset(Group, Tag, Key, _ => trial.cancelled++);
            var b = groups.AcquireAsset(Group, Tag, Key, asset => { quest = (TextAsset)asset; trial.quest++; });
            Exception failure = null;
            Begin(groups, error => { failure = error; trial.done++; });
            trial.pending = trial.reads == 2 && trial.done == 0 && !map && !quest;
            cancel.Dispose();
            trial.order += "X";
            yield return new WaitUntil(() => trial.done != 0);
            if (failure != null) throw failure;
            var entry = groups.Inspect(Group, Tag, Key);
            trial.shared = map && map == quest && map != original && map != obsolete && entry.Asset == map;
            trial.holds = entry.HoldCount;

            publishOld = true;
            yield return new WaitUntil(() => oldDelivered);
            yield return null;
            old.Dispose();
            cancel.Dispose();
            trial.oldGone = !obsolete;
            trial.current = groups.FindAsset(Group, Tag, Key) == map && entry.HoldCount == 2;

            var first = mapFirst ? a : b;
            var last = mapFirst ? b : a;
            first.Dispose();
            first.Dispose();
            yield return null;
            trial.remaining = entry.HoldCount;
            var other = mapFirst ? quest : map;
            trial.survivor = other && groups.FindAsset(Group, Tag, Key) == other && other.text.Trim() == Payload;
            last.Dispose();
            yield return null;
            trial.finalHolds = entry.HoldCount;
            trial.entries = groups.EntryCount(Group, Tag);
            trial.copyGone = !map && !quest;
            trial.originalAlive = original && original.text.Trim() == Payload && bundle && dependency;
            backend.Dispose();
            yield return null;
            trial.unloaded = !bundle && !dependency && !original;
        }

        IEnumerator Start()
        {
            if (!Debug.isDebugBuild) { Application.Quit(1); yield break; }
            Application.runInBackground = true;
            var trace = new Trace
            {
                run = Environment.GetEnvironmentVariable("GG_LEASES_RUN"),
                unity = Application.unityVersion, graphics = SystemInfo.graphicsDeviceType.ToString()
            };
            foreach (bool mapFirst in new[] { true, false })
            {
                yield return Exercise(mapFirst);
                trace.trials.Add(trial);
            }
            File.WriteAllText(Environment.GetEnvironmentVariable("GG_LEASES_PATH"), JsonUtility.ToJson(trace));
            Application.Quit(0);
        }
    }
}
#endif

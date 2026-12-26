using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using GGFramework.GGClient.Flow;
using GGFramework.GGClient.Runtime;
using GGFramework.GGNetwork.Socket;
using GGFramework.GGResource.Groups;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        internal IEnumerator VerifyOwnershipBoundaries(List<string> checks)
        {
            using (var root = new ClientScope("probe"))
            using (var flow = new ClientFlow<string>(root))
            {
                IClientContext scene = null;
                int releases = 0;
                var enter = flow.SwitchAsync("room", stage =>
                {
                    scene = stage.Context;
                    scene.Defer("room", () => releases++);
                    stage.Context.CreateChild("ui").Dispose();
                    return Task.FromResult("room");
                });
                yield return ShowcaseSmoke.Until(() => enter.IsCompleted, "Enter protected scene");
                enter.GetAwaiter().GetResult();
                try { (scene as IDisposable)?.Dispose(); } catch (InvalidOperationException) { }
                bool current = flow.CurrentName == "room" && scene.IsCurrent && releases == 0;
                flow.Dispose();
                ShowcaseSmoke.Check(current && !scene.IsCurrent && releases == 1,
                    "Flow owns a borrowed scene until teardown", checks);
            }

            using (var groups = new ResourceGroups((_, _, _, _) => { }))
            {
                var texture = new Texture2D(2, 2);
                var prefab = Resources.Load<GameObject>("ShowcaseEffects/ShowcaseHit");
                var instance = UnityEngine.Object.Instantiate(prefab);
                instance.SetActive(false);
                const ResourceTag tag = ResourceTag.UI;
                groups.Put("test", tag, new GroupResource("a", "hero", texture));
                groups.Retain("test", tag, "hero");
                groups.Put("test", tag, new GroupResource("b", "hero", instance));
                groups.Release("test", tag, "hero");
                yield return null;
                bool intact = texture == null && instance != null && groups.FindAsset("test", tag, "hero") == instance;
                var held = groups.AcquireAsset("test", tag, "hero", _ => { });
                held.Dispose();
                held.Dispose();
                yield return null;
                ShowcaseSmoke.Check(intact && instance == null && groups.EntryCount("test", tag) == 0,
                    "Group release preserves the replacement prefab", checks);
            }

            using (var server = new ShowcaseWebSocketServer())
            using (var client = new WebSocketPomeloClient())
            {
                int first = 0, late = 0;
                client.OnJson("demo.event", _ =>
                {
                    client.Dispose();
                    Interlocked.Increment(ref first);
                });
                using var subscription = client.SubscribeJson("demo.event", _ => Interlocked.Increment(ref late));
                client.Connect(server.Address, null, null);
                yield return ShowcaseSmoke.Until(() => Volatile.Read(ref first) == 1, "Dispose during a real push");
                yield return null;
                ShowcaseSmoke.Check(Volatile.Read(ref late) == 0,
                    "Disposed socket suppresses remaining push subscribers", checks);
            }
        }
    }
}

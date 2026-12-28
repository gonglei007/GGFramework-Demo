#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.SceneManagement;

namespace GGFramework.Demo
{
    public sealed class LifecyclePlayer : MonoBehaviour
    {
        const string Room = "PerformanceRoom";
        public event Action Pulse;

        [Serializable]
        sealed class Visit
        {
            public string key, events = "";
            public int round, ticket, roots, loaded, after, idle, hits, idleHits;
            public int x, hp, dx, savedX, savedHp, idleX, idleHp;
            public bool restored, sameInstance, staleBlocked, idleBlocked, parked, rootGone;
        }

        [Serializable]
        sealed class Trace
        {
            public string run, unity, graphics, actorEvents = "";
            public int before, after, created, listeners, pooled;
            public bool hostActive, destroyed;
            public List<Visit> visits = new List<Visit>();
        }

        readonly Trace trace = new Trace();
        Visit current;
        Scene host;
        LifecycleActor original;

        void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == Room && mode == LoadSceneMode.Additive) current.events += "L";
        }

        void Changed(Scene from, Scene to)
        {
            if (from == host && to.name == Room) current.events += "R";
            if (from.name == Room && to == host) current.events += "H";
        }

        void Unloaded(Scene scene)
        {
            if (scene.name == Room) current.events += "U";
        }

        void OnDisable()
        {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.activeSceneChanged -= Changed;
            SceneManager.sceneUnloaded -= Unloaded;
        }

        LifecycleActor CreateActor()
        {
            var go = new GameObject("Pooled traveller");
            go.SetActive(false);
            var actor = go.AddComponent<LifecycleActor>();
            actor.Host = this;
            actor.Record = code => trace.actorEvents += code;
            if (++trace.created == 1) original = actor;
            return actor;
        }

        void Park(LifecycleActor actor)
        {
            actor.gameObject.SetActive(false);
            SceneManager.MoveGameObjectToScene(actor.gameObject, host);
        }

        static void Require(bool value, string operation)
        {
            if (!value) throw new InvalidOperationException("Lifecycle probe: " + operation);
        }

        IEnumerator Start()
        {
            if (!Debug.isDebugBuild) { Application.Quit(1); yield break; }
            Application.runInBackground = true;
            trace.run = Environment.GetEnvironmentVariable("GG_LIFECYCLE_RUN");
            trace.unity = Application.unityVersion;
            trace.graphics = SystemInfo.graphicsDeviceType.ToString();
            host = SceneManager.GetActiveScene();
            trace.before = SceneManager.sceneCount;
            SceneManager.sceneLoaded += Loaded;
            SceneManager.activeSceneChanged += Changed;
            SceneManager.sceneUnloaded += Unloaded;
            var pool = new ObjectPool<LifecycleActor>(CreateActor, null, Park,
                actor => Destroy(actor.gameObject), true, 1, 1);
            Func<bool> delayed = null;
            for (int round = 1; round <= 2; round++)
            {
                var checkpoints = new Dictionary<char, string>();
                foreach (char key in round == 1 ? "ABA" : "BAB")
                {
                    Require(!SceneManager.GetSceneByName(Room).isLoaded, "room still loaded");
                    var v = current = new Visit { round = round, key = key.ToString() };
                    trace.visits.Add(v);
                    yield return SceneManager.LoadSceneAsync(Room, LoadSceneMode.Additive);
                    var room = SceneManager.GetSceneByName(Room);
                    Require(room.isLoaded && SceneManager.SetActiveScene(room), "activate");
                    v.loaded = SceneManager.sceneCount;
                    v.roots = room.rootCount;
                    var marker = room.GetRootGameObjects()[0];
                    var actor = pool.Get();
                    if (actor.gameObject.scene != room)
                        SceneManager.MoveGameObjectToScene(actor.gameObject, room);
                    v.sameInstance = actor == original && actor.gameObject.scene == room;
                    v.restored = checkpoints.TryGetValue(key, out string json);
                    actor.Rent(v.restored ? JsonUtility.FromJson<LifecycleActor.State>(json)
                        : new LifecycleActor.State { hp = 100 });
                    yield return null;
                    int ticket = v.ticket = actor.Generation;
                    v.staleBlocked = delayed != null && !delayed();
                    Pulse?.Invoke();
                    v.hits = actor.Hits;
                    v.x = actor.X;
                    v.hp = actor.Health;
                    v.dx = trace.visits.Count;
                    Require(actor.Move(ticket, v.dx), "live move");
                    v.savedX = actor.X;
                    v.savedHp = actor.Health;
                    checkpoints[key] = JsonUtility.ToJson(new LifecycleActor.State { x = actor.X, hp = actor.Health });
                    delayed = () => actor.Move(ticket, 9);
                    pool.Release(actor);
                    v.idleBlocked = !delayed();
                    Pulse?.Invoke();
                    v.idleHits = actor.Hits;
                    v.idleX = actor.X;
                    v.idleHp = actor.Health;
                    v.idle = pool.CountInactive;
                    v.parked = !actor.gameObject.activeSelf && actor.gameObject.scene == host;
                    Require(SceneManager.SetActiveScene(host), "reactivate host");
                    yield return SceneManager.UnloadSceneAsync(room);
                    v.rootGone = !marker && !room.isLoaded && actor;
                    v.after = SceneManager.sceneCount;
                }
            }
            pool.Clear();
            yield return null;
            trace.destroyed = !original;
            trace.pooled = pool.CountAll;
            trace.listeners = Pulse?.GetInvocationList().Length ?? 0;
            trace.after = SceneManager.sceneCount;
            trace.hostActive = SceneManager.GetActiveScene() == host;
            enabled = false;
            File.WriteAllText(Environment.GetEnvironmentVariable("GG_LIFECYCLE_PATH"), JsonUtility.ToJson(trace));
            Application.Quit(0);
        }
    }
}
#endif

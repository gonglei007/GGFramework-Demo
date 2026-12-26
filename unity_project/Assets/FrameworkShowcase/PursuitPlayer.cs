#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.AI;

namespace GGFramework.Demo
{
    // The fixture controls perception and geometry. Unity moves the actor along its own path.
    public sealed class PursuitPlayer : MonoBehaviour
    {
        [Serializable] sealed class Sample
        {
            public int round, tick, target, corners;
            public string phase;
            public float x, z, goalX, length;
            public bool blocked, active, stopped, bound;
        }

        [Serializable] sealed class Trace
        {
            public string run, unity, graphics;
            public int cleanups;
            public List<Sample> samples = new List<Sample>();
        }

        readonly Trace trace = new Trace();
        GameObject root, first, second;
        NavMeshAgent agent;
        NavMeshObstacle obstacle;
        NavMeshData mesh;
        NavMeshDataInstance instance;
        int round, tick;
        static readonly Vector3 Origin = new Vector3(100, 0, 100);
        Vector3 Goal => Origin + Vector3.right * (round == 1 ? 6 : -6);
        Vector3 Home => 2 * Origin - Goal;

        GameObject Spawn(string label, Vector3 point)
        {
            var obj = new GameObject(label);
            obj.transform.SetParent(root.transform);
            obj.transform.position = point;
            return obj;
        }

        void Prepare()
        {
            tick = 0;
            var settings = NavMesh.GetSettingsByID(0);
            var sources = new List<NavMeshBuildSource> {
                new NavMeshBuildSource {
                    shape = NavMeshBuildSourceShape.Box, size = new Vector3(18, 1, 14),
                    transform = Matrix4x4.Translate(Origin - Vector3.up * .5f)
                }
            };
            mesh = NavMeshBuilder.BuildNavMeshData(settings, sources, new Bounds(Origin, new Vector3(20, 6, 16)),
                Vector3.zero, Quaternion.identity);
            instance = NavMesh.AddNavMeshData(mesh);
            root = new GameObject("Pursuit regression");
            first = Spawn("Target A", Goal);
            second = Spawn("Target B", Home);
            second.SetActive(false);
            agent = Spawn("NPC", Home).AddComponent<NavMeshAgent>();
            agent.speed = 4;
            agent.acceleration = 40;
            agent.angularSpeed = 720;
            agent.radius = .5f;
            agent.stoppingDistance = .12f;
            agent.autoRepath = false;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
            var box = Spawn("Gate", Origin + Vector3.up);
            box.SetActive(false);
            obstacle = box.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.size = new Vector3(2, 2, 4);
            obstacle.carving = true;
            obstacle.carveOnlyStationary = false;
        }

        bool Blocked() => NavMesh.Raycast(Home, Goal, out _, NavMesh.AllAreas);

        void Stop()
        {
            // ResetPath can clear the stop flag. Discard residual velocity before waiting.
            agent.ResetPath();
            agent.velocity = Vector3.zero;
            agent.isStopped = true;
        }

        GameObject Visible => first.activeInHierarchy ? first : second.activeInHierarchy ? second : null;

        void Observe(string phase)
        {
            if (++tick > 320) throw new TimeoutException(phase);
            var target = Visible;
            if (!target) Stop();
            var pos = agent.transform.position - Origin;
            var corners = agent.path.corners;
            float length = 0;
            for (int i = 1; i < corners.Length; i++) length += Vector3.Distance(corners[i-1], corners[i]);
            trace.samples.Add(new Sample {
                round = round, tick = tick, phase = phase, x = pos.x, z = pos.z,
                target = !target ? 0 : target == first ? 1 : 2,
                goalX = agent.hasPath ? agent.destination.x - Origin.x : 0,
                corners = corners.Length, length = length, blocked = Blocked(),
                active = agent.hasPath, stopped = agent.isStopped, bound = agent.isOnNavMesh
            });
        }

        void Chase(string phase)
        {
            var path = new NavMeshPath();
            if (!Visible || !agent.CalculatePath(Visible.transform.position, path)
                || path.status != NavMeshPathStatus.PathComplete || !agent.SetPath(path))
                throw new InvalidOperationException("Incomplete path at " + phase);
            agent.isStopped = false;
            Observe(phase);
        }

        IEnumerator Trial()
        {
            Prepare();
            yield return null;
            Chase("direct");
            while (Vector3.Distance(agent.transform.position, Home) < 2)
            {
                yield return null;
                Observe("approach");
            }
            Stop();
            obstacle.gameObject.SetActive(true);
            do
            {
                yield return null;
                Observe("carve");
            } while (!Blocked());
            Chase("detour");
            while (Vector3.Distance(agent.transform.position, Goal) > 2)
            {
                yield return null;
                Observe("around");
            }

            first.SetActive(false);
            Observe("lost");
            obstacle.gameObject.SetActive(false);
            for (int i = 0; i < 12 || Blocked(); i++)
            {
                yield return null;
                Observe("idle");
            }
            second.SetActive(true);
            Chase("reacquired");
            while (Vector3.Distance(agent.transform.position, Home) > .24f)
            {
                yield return null;
                Observe("return");
            }
            Stop();
            yield return null;
            Observe("arrived");

            Destroy(root);
            yield return null;
            instance.Remove();
            Destroy(mesh);
            yield return null;
            if (agent || first || second || obstacle || root || mesh || instance.valid
                || NavMesh.SamplePosition(Home, out _, .5f, NavMesh.AllAreas))
                throw new InvalidOperationException("Navigation fixture leaked");
            trace.cleanups++;
        }

        IEnumerator Start()
        {
            if (!Debug.isDebugBuild) { Application.Quit(1); yield break; }
            Application.runInBackground = true;
            Time.captureDeltaTime = .05f;
            trace.run = Environment.GetEnvironmentVariable("GG_PURSUIT_RUN");
            trace.unity = Application.unityVersion;
            trace.graphics = SystemInfo.graphicsDeviceType.ToString();
            for (round = 1; round <= 2; round++) yield return Trial();
            File.WriteAllText(Environment.GetEnvironmentVariable("GG_PURSUIT_PATH"), JsonUtility.ToJson(trace));
            Application.Quit(0);
        }
    }
}
#endif

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace GGFramework.Demo
{
    // Isolated Win64 development probe. One scripted displacement per rendered frame.
    public sealed class MotionPlayer : MonoBehaviour
    {
        const int World = 26, Panel = 27, Marker = 28, Size = 96;
        const float Full = 4f, Radius = .25f, Gap = .1f, Step = .02f;
        [Serializable] sealed class Sample
        {
            public int round, tick, rawBlue, rawRed, blue, red;
            public float x, cameraX, hit, arm;
            public bool side, ray;
        }
        [Serializable] sealed class Trace
        {
            public string run, unity, graphics;
            public int cleanups;
            public List<Sample> samples = new List<Sample>();
        }
        readonly Trace trace = new Trace();
        GameObject root;
        CharacterController actor;
        BoxCollider panel;
        Camera view;
        Material blue, red;
        RenderTexture target;
        Texture2D pixels;
        float arm;

        IEnumerator Start()
        {
            if (!Debug.isDebugBuild || SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11)
            {
                Application.Quit(1);
                yield break;
            }
            Application.runInBackground = true;
            trace.run = Environment.GetEnvironmentVariable("GG_MOTION_RUN");
            trace.unity = Application.unityVersion;
            trace.graphics = SystemInfo.graphicsDeviceType.ToString();
            for (int round = 1; round <= 2; round++)
            {
                Prepare();
                for (int tick = 1; tick <= 60; tick++)
                {
                    yield return null;
                    Measure(round, tick);
                }
                view.targetTexture = null;
                target.Release();
                Destroy(root);
                Destroy(blue);
                Destroy(red);
                Destroy(pixels);
                Destroy(target);
                yield return null;
                if (root || actor || panel || view || blue || red || target || pixels)
                    throw new InvalidOperationException("Motion fixture was not destroyed");
                trace.cleanups++;
            }
            File.WriteAllText(Environment.GetEnvironmentVariable("GG_MOTION_PATH"), JsonUtility.ToJson(trace));
            Application.Quit(0);
        }

        GameObject Child(string label, int layer, Transform parent)
        {
            var child = new GameObject(label) { layer = layer };
            child.transform.SetParent(parent, false);
            return child;
        }

        void Card(Transform parent, Material material, Vector3 size, float z)
        {
            var card = GameObject.CreatePrimitive(PrimitiveType.Quad);
            card.GetComponent<Collider>().enabled = false;
            card.layer = Marker;
            card.transform.SetParent(parent, false);
            card.transform.localPosition = Vector3.forward * z;
            card.transform.localScale = size;
            card.GetComponent<Renderer>().sharedMaterial = material;
        }

        void Prepare()
        {
            root = new GameObject("Motion probe");
            // Do not register any collider at the origin while assembling the fixture.
            root.SetActive(false);
            var shader = Resources.Load<Shader>("MotionMask");
            if (!shader || !shader.isSupported) throw new InvalidOperationException("Missing motion mask");
            blue = new Material(shader) { color = Color.blue };
            red = new Material(shader) { color = Color.red };
            actor = Child("Walker", World, root.transform).AddComponent<CharacterController>();
            actor.height = 2;
            actor.radius = .5f;
            actor.skinWidth = .02f;
            actor.stepOffset = 0;
            actor.minMoveDistance = 0;
            Card(actor.transform, blue, new Vector3(.6f, 1.6f, 1), 0);
            var wall = Child("Stop", World, root.transform).AddComponent<BoxCollider>();
            wall.size = new Vector3(.2f, 4, 8);
            wall.transform.position = Vector3.right * 2.6f;
            var screen = Child("Occluder", Panel, root.transform);
            screen.transform.position = new Vector3(8, 0, -2.2f);
            panel = screen.AddComponent<BoxCollider>();
            panel.size = new Vector3(4, 4, .2f);
            Card(panel.transform, red, new Vector3(4, 4, 1), -.1f);
            arm = Full;
            view = Child("Follow", Marker, root.transform).AddComponent<Camera>();
            view.enabled = false;
            view.cullingMask = 1 << Marker;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = Color.black;
            view.allowHDR = view.allowMSAA = false;
            view.fieldOfView = 60;
            view.nearClipPlane = .05f;
            target = new RenderTexture(Size, Size, 24);
            view.targetTexture = target;
            view.aspect = 1;
            pixels = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            root.SetActive(true);
            Physics.SyncTransforms();
            Vector3 axis = Vector3.up * (actor.height / 2 - actor.radius);
            if (Physics.CheckCapsule(actor.transform.position - axis, actor.transform.position + axis,
                    actor.radius, 1 << Panel, QueryTriggerInteraction.Ignore))
                throw new InvalidOperationException("Camera panel overlaps the spawn capsule");
            Physics.IgnoreCollision(actor, panel);
        }

        void Measure(int round, int tick)
        {
            // The wall blocks movement. The separate panel moves behind the actor.
            float speed = tick <= 30 ? 5 : tick <= 38 ? -5 : 0;
            var flags = actor.Move(Vector3.right * (speed * Step));
            var pivot = actor.transform.position;
            bool edge = tick >= 27 && tick <= 31;
            bool covered = tick >= 13 && tick <= 23;
            panel.transform.position = pivot + new Vector3(covered ? 0 : edge ? 2.15f : 8, 0, -2.2f);
            Physics.SyncTransforms();
            bool ray = Physics.Raycast(pivot, Vector3.back, Full, 1 << Panel, QueryTriggerInteraction.Ignore);
            bool blocked = Physics.SphereCast(pivot, Radius, Vector3.back, out var hit, Full,
                1 << Panel, QueryTriggerInteraction.Ignore);
            float limit = blocked ? hit.distance - Gap : Full;
            arm = limit < arm ? limit : Mathf.MoveTowards(arm, limit, 10 * Step);
            var row = new Sample {
                round = round, tick = tick, x = pivot.x, side = (flags & CollisionFlags.Sides) != 0,
                ray = ray, hit = blocked ? hit.distance : -1
            };
            Capture(pivot, Full, out row.rawBlue, out row.rawRed);
            Capture(pivot, arm, out row.blue, out row.red);
            row.cameraX = view.transform.position.x;
            row.arm = pivot.z - view.transform.position.z;
            trace.samples.Add(row);
        }

        void Capture(Vector3 pivot, float distance, out int markerPixels, out int panelPixels)
        {
            view.transform.position = pivot + Vector3.back * distance;
            var previous = RenderTexture.active;
            try
            {
                view.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, Size, Size), 0, 0, false);
            }
            finally { RenderTexture.active = previous; }
            markerPixels = panelPixels = 0;
            foreach (var color in pixels.GetPixels32())
            {
                if (color.b > 200 && color.r < 30) markerPixels++;
                if (color.r > 200 && color.b < 30) panelPixels++;
            }
        }
    }
}
#endif

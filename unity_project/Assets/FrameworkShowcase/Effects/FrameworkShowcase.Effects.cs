using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGRendering.Effects;
using GGFramework.GGResource.Groups;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace GGFramework.Demo
{
    internal sealed class ShowcaseHitScope
    {
        public const string Hit = "ShowcaseHit";
        public const string Ring = "ShowcaseShockwave";
        public const string Trail = "ShowcaseTrail";
        private const string ResourcePath = "ShowcaseEffects/";
        private const int PreviewLayer = 30;
        private readonly ResourceGroups groups;
        private readonly Camera camera;
        private readonly CancellationTokenSource lifetime = new();
        private sealed class PendingLoad
        {
            public readonly TaskCompletionSource<EffectPrefabLease> Completion =
                new(TaskCreationOptions.RunContinuationsAsynchronously);
            public IDisposable Registration;
        }

        private readonly Dictionary<string, PendingLoad> pending = new(StringComparer.Ordinal);
        private Material markerMaterial;
        private bool closing;

        public Scene Scene { get; }
        public EffectPlayer Player { get; }
        public CameraEffects CameraMotion { get; }
        public ScreenEffects Overlay { get; }
        public RenderTexture Preview { get; private set; }
        public int Reads { get; private set; }
        public int Leases { get; private set; }

        public ShowcaseHitScope()
        {
            Scene = SceneManager.CreateScene("GGRendering Hit Preview");
            var root = new GameObject("Scene-owned hit effects");
            SceneManager.MoveGameObjectToScene(root, Scene);
            groups = new ResourceGroups(Read);
            Player = root.AddComponent<EffectPlayer>();
            Player.Initialize(Acquire, maxIdlePerPrefab: 2);
            Overlay = root.AddComponent<ScreenEffects>();

            var view = new GameObject("Hit effect camera");
            view.transform.SetParent(root.transform, false);
            view.transform.localPosition = new Vector3(0, 0, -6);
            camera = view.AddComponent<Camera>();
            CameraMotion = view.AddComponent<CameraEffects>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.05f, .09f, .15f);
            camera.cullingMask = 1 << PreviewLayer;
            camera.orthographic = true;
            camera.orthographicSize = 2.8f;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                camera.enabled = false;
                return;
            }
            AddPreviewMarker(root.transform);
            Preview = new RenderTexture(560, 220, 16) { name = "Hit effect preview" };
            camera.targetTexture = Preview;
        }

        private void AddPreviewMarker(Transform parent)
        {
            var shader = Shader.Find("Sprites/Default");
            if (!shader) return;
            markerMaterial = new Material(shader);
            var marker = new GameObject("Preview target") { layer = PreviewLayer };
            marker.transform.SetParent(parent, false);
            var line = marker.AddComponent<LineRenderer>();
            line.sharedMaterial = markerMaterial;
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = 4;
            line.SetPositions(new[] { Vector3.up, Vector3.right, Vector3.down, Vector3.left });
            line.widthMultiplier = .03f;
            line.startColor = line.endColor = new Color(.21f, .5f, .58f);
            line.sortingOrder = -1;
        }

        public Task<EffectPlayback> PlayAsync(float duration = 1.5f) => PlayAsync(Hit, duration);

        public Task<EffectPlayback> PlayAsync(string key, float duration = 1.5f) =>
            Player.PlayAsync(key, Vector3.zero, Quaternion.identity, duration, lifetime.Token);

        private Task<EffectPrefabLease> Acquire(string key)
        {
            if (key != Hit && key != Ring && key != Trail) throw new ArgumentOutOfRangeException(nameof(key));
            var request = new PendingLoad();
            pending.Add(key, request);
            GameObject prefab = null;
            request.Registration = groups.Listen(key, ResourceTag.VFX, key,
                entry => prefab = entry.assetObject as GameObject, retain: true);
            groups.Add(key, new GroupResourceRequest<ResourceTag>(key, ResourceTag.VFX, ResourcePath + key, 0));
            groups.Start(key, null, error =>
            {
                pending.Remove(key);
                if (error != null || !prefab)
                {
                    request.Registration.Dispose();
                    request.Completion.TrySetException(error ?? new IOException("Effect prefab is missing: " + key));
                    return;
                }
                Leases++;
                request.Completion.TrySetResult(new EffectPrefabLease(prefab, new ResourceReference(this, request.Registration)));
            });
            return request.Completion.Task;
        }

        private void Read(string path, string name, Action<Object> loaded, Action<Exception> done)
        {
            Reads++;
            var request = Resources.LoadAsync<GameObject>(path);
            request.completed += _ =>
            {
                if (closing) return;
                if (request.asset is GameObject prefab) loaded(prefab);
                done(request.asset ? null : new IOException("Cannot load " + path + " from Resources."));
            };
        }

        public AsyncOperation Close()
        {
            closing = true;
            lifetime.Cancel();
            foreach (var request in pending.Values)
            {
                request.Registration?.Dispose();
                request.Completion.TrySetCanceled();
            }
            pending.Clear();
            if (markerMaterial) Object.Destroy(markerMaterial);
            if (camera) camera.targetTexture = null;
            if (Preview)
            {
                Preview.Release();
                Object.Destroy(Preview);
                Preview = null;
            }
            var unload = Scene.isLoaded ? SceneManager.UnloadSceneAsync(Scene) : null;
            if (unload == null) ReleaseResources();
            else unload.completed += _ => ReleaseResources();
            return unload;
        }

        private void ReleaseResources()
        {
            groups.Dispose();
            lifetime.Dispose();
        }

        private sealed class ResourceReference : IDisposable
        {
            private readonly ShowcaseHitScope scope;
            private IDisposable reference;

            public ResourceReference(ShowcaseHitScope scope, IDisposable reference)
            {
                this.scope = scope;
                this.reference = reference;
            }

            public void Dispose()
            {
                if (reference == null) return;
                reference.Dispose();
                reference = null;
                scope.Leases--;
            }
        }
    }

    public partial class FrameworkShowcase
    {
        private ShowcaseHitScope hitScope;
        private EffectPlayback lastHit;
        private AsyncOperation leavingHitScene;
        private bool loadingHit;
        private string lastEffect = ShowcaseHitScope.Hit;
        private string hitStatus = "尚未加载命中特效。";

        internal ShowcaseHitScope OpenHitScene()
        {
            if (leavingHitScene != null && !leavingHitScene.isDone)
                throw new InvalidOperationException("The previous effect scene is still unloading.");
            return hitScope ??= new ShowcaseHitScope();
        }

        internal AsyncOperation CloseHitScene()
        {
            if (hitScope == null) return leavingHitScene;
            var scope = hitScope;
            hitScope = null;
            lastHit = null;
            leavingHitScene = scope.Close();
            hitStatus = "特效场景正在卸载。";
            if (leavingHitScene != null)
                leavingHitScene.completed += _ =>
                {
                    if (disposed || hitScope != null) return;
                    hitStatus = $"已卸载，资源租约 {scope.Leases}。";
                    Log(hitStatus);
                };
            return leavingHitScene;
        }

        private async void PlayFromUi(string key, string label)
        {
            var scope = OpenHitScene();
            loadingHit = true;
            hitStatus = $"GGResource 正在准备{label}…";
            try
            {
                var playback = await scope.PlayAsync(key);
                if (scope != hitScope) return;
                lastHit = playback;
                lastEffect = key;
                hitStatus = $"播放{label}，实例 ID {playback.Instance.GetInstanceID()}。";
                Log(hitStatus);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (scope == hitScope) { hitStatus = error.Message; Log(hitStatus); }
            }
            finally { loadingHit = false; }
        }

        private void DrawHitEffects()
        {
            Heading("GGRendering / 2D、摄像机和全屏特效",
                "播放任意 2D 特效，体验异步读取与实例复用。摄像机动效作用于预览区域，全屏覆盖层作用于整个体验窗口。");
            GUILayout.Label(hitStatus, textStyle);
            var scope = hitScope;
            GUILayout.Label(scope == null ? "当前无特效场景" :
                $"加载 {scope.Reads} 次 · 播放 {scope.Player.ActiveCount} · 池中 {scope.Player.CountIdle(lastEffect)} · 租约 {scope.Leases}", smallStyle);

            GUILayout.BeginHorizontal();
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && !loadingHit && (leavingHitScene == null || leavingHitScene.isDone);
            if (GUILayout.Button("命中火花", buttonStyle)) PlayFromUi(ShowcaseHitScope.Hit, "命中火花");
            if (GUILayout.Button("2D 冲击波", buttonStyle)) PlayFromUi(ShowcaseHitScope.Ring, "冲击波");
            if (GUILayout.Button("2D 方向火花", buttonStyle)) PlayFromUi(ShowcaseHitScope.Trail, "方向火花");
            GUI.enabled = wasEnabled && lastHit?.IsPlaying == true;
            if (GUILayout.Button("提前停止", buttonStyle))
            {
                int id = lastHit.Instance.GetInstanceID();
                lastHit.Stop();
                hitStatus = $"提前停止并归还实例 {id}。";
                Log(hitStatus);
            }
            GUI.enabled = wasEnabled && hitScope != null;
            if (GUILayout.Button("卸载特效场景", buttonStyle)) CloseHitScene();
            GUI.enabled = wasEnabled;
            GUILayout.EndHorizontal();
            GUI.enabled = wasEnabled && (leavingHitScene == null || leavingHitScene.isDone);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("摄像机震动", buttonStyle)) OpenHitScene().CameraMotion.Shake(.3f, .5f);
            if (GUILayout.Button("摄像机推近", buttonStyle)) OpenHitScene().CameraMotion.PunchZoom(.34f, .65f);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("全屏闪光", buttonStyle)) OpenHitScene().Overlay.Flash(new Color(.7f, .9f, 1, .8f), .45f);
            if (GUILayout.Button("受击暗角", buttonStyle)) OpenHitScene().Overlay.VignettePulse(new Color(.8f, .08f, .12f, .92f), .9f);
            if (GUILayout.Button("淡黑转场", buttonStyle)) OpenHitScene().Overlay.FadePulse(Color.black, 1.15f);
            GUILayout.EndHorizontal();
            GUI.enabled = wasEnabled;
            Rect preview = GUILayoutUtility.GetAspectRect(560f / 220f, GUILayout.MaxWidth(560));
            if (hitScope?.Preview is RenderTexture texture)
                GUI.DrawTexture(preview, texture, ScaleMode.ScaleToFit, false);
        }
    }
}

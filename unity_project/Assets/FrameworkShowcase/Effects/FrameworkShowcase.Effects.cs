using System;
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
        private const string ResourcePath = "ShowcaseEffects/" + Hit;
        private const int PreviewLayer = 30;
        private readonly ResourceGroups groups;
        private readonly Camera camera;
        private readonly CancellationTokenSource lifetime = new();
        private TaskCompletionSource<EffectPrefabLease> pending;
        private IDisposable pendingRegistration;
        private bool closing;

        public Scene Scene { get; }
        public EffectPlayer Player { get; }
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
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;

            var view = new GameObject("Hit effect camera");
            view.transform.SetParent(root.transform, false);
            view.transform.localPosition = new Vector3(0, 0, -6);
            camera = view.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.05f, .09f, .15f);
            camera.cullingMask = 1 << PreviewLayer;
            camera.orthographic = true;
            camera.orthographicSize = 2.8f;
            Preview = new RenderTexture(560, 220, 16) { name = "Hit effect preview" };
            camera.targetTexture = Preview;
        }

        public Task<EffectPlayback> PlayAsync(float duration = 1.5f) =>
            Player.PlayAsync(Hit, Vector3.zero, Quaternion.identity, duration, lifetime.Token);

        private Task<EffectPrefabLease> Acquire(string key)
        {
            if (key != Hit) throw new ArgumentOutOfRangeException(nameof(key));
            var request = new TaskCompletionSource<EffectPrefabLease>(TaskCreationOptions.RunContinuationsAsynchronously);
            pending = request;
            GameObject prefab = null;
            // Keep the Groups reference alive for the lifetime of the pool.
            pendingRegistration = groups.Listen(Hit, ResourceTag.VFX, key,
                entry => prefab = entry.assetObject as GameObject, retain: true);
            groups.Add(Hit, new GroupResourceRequest<ResourceTag>(key, ResourceTag.VFX, ResourcePath, 0));
            groups.Start(Hit, null, error =>
            {
                var registration = pendingRegistration;
                pendingRegistration = null;
                pending = null;
                if (error != null || !prefab)
                {
                    registration.Dispose();
                    request.TrySetException(error ?? new IOException("Effect prefab is missing: " + key));
                    return;
                }
                Leases++;
                request.TrySetResult(new EffectPrefabLease(prefab, new ResourceReference(this, registration)));
            });
            return request.Task;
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
            pendingRegistration?.Dispose();
            pendingRegistration = null;
            pending?.TrySetCanceled();
            pending = null;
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

        private async void PlayHitFromUi()
        {
            var scope = OpenHitScene();
            loadingHit = true;
            hitStatus = "GGResource 正在异步读取命中特效 Prefab…";
            try
            {
                var playback = await scope.PlayAsync();
                if (scope != hitScope) return;
                lastHit = playback;
                hitStatus = $"播放中，实例 ID {playback.Instance.GetInstanceID()}。";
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
            Heading("GGRendering / 命中特效",
                "首次播放经 GGResource 异步读取粒子 Prefab。提前停止后再播放，比对实例 ID。卸载会销毁已播放和池中实例，再释放 Prefab 引用。");
            GUILayout.Label(hitStatus, textStyle);
            var scope = hitScope;
            GUILayout.Label(scope == null ? "当前无特效场景" :
                $"加载 {scope.Reads} 次 · 播放 {scope.Player.ActiveCount} · 池中 {scope.Player.CountIdle(ShowcaseHitScope.Hit)} · 租约 {scope.Leases}", smallStyle);

            GUILayout.BeginHorizontal();
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && !loadingHit && (leavingHitScene == null || leavingHitScene.isDone);
            if (GUILayout.Button("播放命中特效", buttonStyle)) PlayHitFromUi();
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
            Rect preview = GUILayoutUtility.GetAspectRect(560f / 220f, GUILayout.MaxWidth(560));
            if (hitScope?.Preview is RenderTexture texture)
                GUI.DrawTexture(preview, texture, ScaleMode.ScaleToFit, false);
        }
    }
}

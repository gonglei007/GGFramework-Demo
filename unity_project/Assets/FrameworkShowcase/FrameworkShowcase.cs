using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using GGFramework.Core;
using GGFramework.GGTask;
using UnityEngine;
using PackagedUIBase = GGFramework.GGUI.UIBase;
using PackagedUIPage = GGFramework.GGUI.UIPage;
using PackagedUISystem = GGFramework.GGUI.UISystem;
using PackagedUIWindow = GGFramework.GGUI.UIWindow;

namespace GGFramework.Demo
{
    /// <summary>Independent entry point; deliberately does not initialize GameSystem or its live services.</summary>
    public partial class FrameworkShowcase : MonoBehaviour
    {
        public enum Flow { Idle, Running, Paused }
        public struct CoinEvent { public int Amount; }
        public readonly EventBus Events = new EventBus();
        public readonly StateMachine<Flow> Machine = new StateMachine<Flow>();
        public int Coins { get; private set; }
        public int BackgroundCompletions { get; private set; }
        public int CoroutineCompletions { get; private set; }
        public bool ResourceBusy { get; private set; }
        public string ResourceStatus { get; private set; } = "尚未加载";
        public int UserEventCount { get; private set; }
        public UserSystem.Events LastUserEvent { get; private set; }
        public ShowcaseSDK SimulatedSDK { get; private set; }
        public string ServerAddress { get { return server == null ? "回环服务不可用" : server.Address; } }
        public int ActiveCount { get { return active.Count; } }
        public int InactiveCount { get { return pool.CountInactive; } }
        public ResourceObject CachedResource { get { return resources.GetObject(ResourceSystem.Tag.Other, "ShowcaseConfig"); } }
        public PackagedUIPage CurrentPage => Ui ? Ui.GetCurrentPage() : null;
        public bool WindowShowing { get { return window != null && window.IsShowing(); } }

        private readonly List<string> messages = new List<string>();
        private readonly List<GameObject> active = new List<GameObject>();
        private GameObjectPool pool;
        private ResourceSystem resources;
        private Loxodon.Framework.Bundles.LocalResources localResources;
        internal PackagedUISystem Ui { get; private set; }
        private UserSystem user;
        private ShowcaseServer server;
        private PackagedUIWindow window;
        private bool subscribed;
        private bool backgroundBusy;
        private bool coroutineBusy;
        private bool ready;
        private bool disposed;

        private void Awake()
        {
            // Also supports entering Play Mode repeatedly with domain reload disabled.
            SingletonLifetime.IsQuitting = false;
            MainThreadDispatcher.Initialize();
            var dispatcher = MainThreadDispatcher.Instance;
            resources = ResourceSystem.Instance;
            resources.Group = "showcase";
            localResources = new Loxodon.Framework.Bundles.LocalResources();
            Ui = ShowcaseUi.Create(transform, "Showcase UI Root");
            var viewTemplates = new GameObject("Showcase UI templates");
            viewTemplates.SetActive(false);
            viewTemplates.transform.SetParent(transform, false);
            CreateUI<PackagedUIPage>("Home", PackagedUISystem.UILayer.Page, viewTemplates.transform);
            CreateUI<PackagedUIPage>("Inventory", PackagedUISystem.UILayer.Page, viewTemplates.transform);
            window = CreateUI<PackagedUIWindow>("Details", PackagedUISystem.UILayer.Window, viewTemplates.transform);
            Destroy(viewTemplates);
            Ui.PresentPage("Home");

            var template = new GameObject("Pooled token template");
            template.transform.SetParent(transform, false);
            template.SetActive(false);
            pool = new GameObjectPool(template, transform, preload: 3, maxSize: 8);
            Machine.Configure(Flow.Running, onEnter: () => Log("FSM: 进入 Running"));
            Machine.AddTransitionGuard(Flow.Idle, Flow.Running, () => Coins >= 1);
            Machine.ChangeState(Flow.Idle);
            SubscribeCoins(true);
            user = UserSystem.Instance;
            SimulatedSDK = new ShowcaseSDK(user);
            user.ConfigureSDK(SimulatedSDK);
            user.onEvent += OnUserEvent;
            user.Init();
            try { server = new ShowcaseServer(System.IO.Path.Combine(Application.streamingAssetsPath, "ShowcaseBundles")); }
            catch (Exception e) { Log("无法启动回环服务: " + e.Message); }
            ResetBudgetExperience();
            ready = true;
            Log("体验大厅已就绪。所有示例只使用本机数据与回环 HTTP。");
        }

        private void Update()
        {
            Machine.Update(Time.deltaTime);
            UpdateShowcaseSocket();
        }

        public void Log(string message)
        {
            messages.Insert(0, DateTime.Now.ToString("HH:mm:ss") + "  " + message);
            if (messages.Count > 60) messages.RemoveAt(messages.Count - 1);
        }

        public void SubscribeCoins(bool value)
        {
            if (subscribed == value) return;
            subscribed = value;
            if (value) Events.Subscribe<CoinEvent>(OnCoins);
            else Events.Unsubscribe<CoinEvent>(OnCoins);
        }
        private void OnCoins(CoinEvent e) { Coins += e.Amount; Log("EventBus: 金币更新为 " + Coins); }
        public void PublishCoin() { Events.Publish(new CoinEvent { Amount = 1 }); }
        public bool ChangeFlow(Flow state)
        {
            bool changed = Machine.ChangeState(state);
            Log(changed ? "FSM: " + state : "FSM: 转移被拒绝（状态相同或金币不足）");
            return changed;
        }
        public int SpawnToken()
        {
            var token = pool.Get();
            active.Add(token);
            Log("Pool.Get: instanceID=" + token.GetInstanceID());
            return token.GetInstanceID();
        }
        public void ReleaseToken()
        {
            if (active.Count == 0) return;
            var token = active[active.Count - 1];
            active.RemoveAt(active.Count - 1);
            Log("Pool.Release: instanceID=" + token.GetInstanceID());
            pool.Release(token);
        }
        public void RunBackground()
        {
            if (backgroundBusy) return;
            backgroundBusy = true;
            // Singleton creation happens on Unity's main thread, not inside the worker.
            TaskSystem.Instance.QueueJob(() =>
            {
                string digest = FormatUtil.Md5Hex("GGFramework");
                int worker = Thread.CurrentThread.ManagedThreadId;
                MainThreadDispatcher.Post(() =>
                {
                    if (disposed) return;
                    backgroundBusy = false;
                    BackgroundCompletions++;
                    Log("Task → 主线程: worker=" + worker + ", main=" + Thread.CurrentThread.ManagedThreadId + ", MD5=" + digest);
                });
                return null;
            });
        }
        public void RunCoroutine()
        {
            if (coroutineBusy) return;
            coroutineBusy = true;
            CoroutineUtil.DoCoroutine(Delay(), () =>
            {
                if (disposed) return;
                coroutineBusy = false;
                CoroutineCompletions++;
                Log("CoroutineUtil: 延迟任务完成");
            });
        }
        private IEnumerator Delay() { yield return new WaitForSecondsRealtime(0.3f); }

        public void LoadResource(bool missing = false)
        {
            if (ResourceBusy) return;
            StartCoroutine(LoadConfig(missing));
        }
        private IEnumerator LoadConfig(bool missing)
        {
            if (!missing && CachedResource != null)
            {
                resources.Retain(ResourceSystem.Tag.Other, "ShowcaseConfig");
                ResourceStatus = "缓存命中；引用 +1";
                Log(ResourceStatus);
                yield break;
            }
            ResourceBusy = true;
            ResourceStatus = "异步加载中…";
            var request = localResources.LoadAssetAsync<TextAsset>(missing ? "FrameworkShowcase/Missing" : "FrameworkShowcase/Config");
            while (!request.IsDone) yield return null;
            ResourceBusy = false;
            var text = request.Exception == null ? request.Result : null;
            if (text == null) { ResourceStatus = "资源不存在；可继续加载正常资源"; Log(ResourceStatus); yield break; }
            // Cache an owned runtime copy. Never pass an imported project asset to DestroyObject.
            var owned = new TextAsset(text.text);
            resources.SetObject(resources.Group, ResourceSystem.Tag.Other, new ResourceObject("resources", "ShowcaseConfig", owned));
            resources.Retain(ResourceSystem.Tag.Other, "ShowcaseConfig");
            ResourceStatus = "GGResource LocalResources → ResourceSystem 缓存成功";
            Log(ResourceStatus);
        }
        public void ReleaseResource()
        {
            resources.DestroyObject(ResourceSystem.Tag.Other, "ShowcaseConfig");
            ResourceStatus = CachedResource == null ? "引用归零，缓存已释放" : "已释放一个引用，资源仍可使用";
            Log(ResourceStatus);
        }

        private T CreateUI<T>(string name, PackagedUISystem.UILayer layer, Transform templates) where T : PackagedUIBase
        {
            var source = new GameObject(name, typeof(RectTransform));
            source.transform.SetParent(templates, false);
            source.AddComponent<T>();
            var view = (T)Ui.Create(layer, name, source);
            Ui.SetUIBase(layer, name, view);
            return view;
        }

        public void OpenInventory()
        {
            var previous = CurrentPage;
            if (!Ui.IsPageInStack("Inventory")) Ui.PresentPage("Inventory");
            HandlePageChanged(previous);
            Log("UISystem: 当前页=" + CurrentPage.Name);
        }
        public void Back()
        {
            var previous = CurrentPage;
            if (CurrentPage != null && CurrentPage.Name != "Home") Ui.DismissPage();
            HandlePageChanged(previous);
            Log("UISystem: 返回 " + (CurrentPage == null ? "空栈" : CurrentPage.Name));
        }
        public void ShowDetails() { Ui.ShowWindow("Details"); Log("Window 归属=" + window.Parent.Name); }
        public void HideDetails() { Ui.HideAllWindows(); Log("所有窗口已关闭"); }

        private void OnUserEvent(UserSystem.States state, UserSystem.Events evt, object value)
        {
            LastUserEvent = evt;
            UserEventCount++;
            Log("UserSystem: " + state + " / " + evt + " / " + value);
        }
        public void Login(bool fail = false) { SimulatedSDK.FailNextLogin = fail; user.Login(); }
        public void Logout() { user.SDKLogout(); }
        public bool LoggedIn { get { return user.HasLogined(); } }
        public void Pay(ShowcaseSDK.PaymentResult result)
        {
            SimulatedSDK.NextPayment = result;
            user.SDKPay(new UserSystem.Order { id = "demo-order", productID = "demo-coins", price = 0, name = "模拟金币" });
        }

        private void OnDestroy()
        {
            disposed = true;
            pageGeneration.Dispose();
            StopAllCoroutines();
            DisposeAuthExperience();
            CloseShowcaseSocket();
            DisposeGroupExperience();
            DisposeHotUpdate();
            DisposeBudgetExperience();
            DisposeOptionalCore();
            DisposeLoopbackHttp();
            server?.Dispose();
            localResources?.Dispose();
            if (user != null) user.onEvent -= OnUserEvent;
            Events.Clear();
            if (pool != null) { foreach (var token in active) pool.Release(token); pool.Clear(); }
            if (resources != null)
                while (CachedResource != null) resources.DestroyObject(ResourceSystem.Tag.Other, "ShowcaseConfig");
        }
    }
}

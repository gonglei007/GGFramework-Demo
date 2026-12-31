using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGClient.Runtime;
using GGFramework.Core;
using GGFramework.GGClient.Startup;
using GGFramework.GGTask;
using UnityEngine;
using GGFramework.GGUser.Channels;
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
        public int UserEventCount { get; private set; }
        public ChannelSdkEventKind LastUserEvent { get; private set; }
        public ShowcaseSDK SimulatedSDK { get; private set; }
        public string ServerAddress { get { return server == null ? "回环服务不可用" : server.Address; } }
        public int ActiveCount { get { return active.Count; } }
        public int InactiveCount { get { return pool.CountInactive; } }
        public PackagedUIPage CurrentPage => Ui ? Ui.GetCurrentPage() : null;
        public bool WindowShowing { get { return window != null && window.IsShowing(); } }

        private readonly List<string> messages = new List<string>();
        private readonly List<GameObject> active = new List<GameObject>();
        private GameObjectPool pool;
        private Transform tokenRoot;
        internal PackagedUISystem Ui { get; private set; }
        private ChannelSdkSession channelSession;
        private ShowcaseServer server;
        private PackagedUIWindow window;
        private bool subscribed;
        private bool backgroundBusy;
        private bool coroutineBusy;
        private bool ready;
        private bool disposed;
        private readonly GameClient runtime = new();
        internal StartupShowcase.LobbyData StartupData { get; private set; }

        internal void AcceptStartupHandoff(StartupHandoff handoff, StartupShowcase.LobbyData data,
            GGFramework.GGUser.Auth.GameServerSession session, ShowcaseServer authServer)
        {
            if (StartupData != null || data.IsDisposed || !ready) throw new InvalidOperationException("Invalid lobby handoff.");
            runtime.SessionContext.Own(handoff);
            Log($"ClientStartup 交接 {data.Version}：{data.Text}");
            if (session != null)
            {
                startupAuthServer = authServer;
                authSession = session;
            }
            StartupData = data;
            if (data.Preload is { IsDisposed: false } preload)
            {
                if (preload.Products != null) products = preload.Products;
                lastValidCatalog = preload.ShopVersion;
                effectCatalog = preload.Recipes;
                PageLoadedContent = preload.Borrow(LobbyPreload.Home).text.Trim();
                Log($"{preload.Title} · {PageLoadedContent} · {preload.Summary}");
            }
            if (data.AsyncSummary != null)
            {
                Log("CsAsync · " + data.AsyncSummary);
                SelectShowcaseTab(AsyncTab);
            }
        }

        private void Awake()
        {
            // Also supports entering Play Mode repeatedly with domain reload disabled.
            SingletonLifetime.IsQuitting = false;
            MainThreadDispatcher.Initialize();
            var dispatcher = MainThreadDispatcher.Instance;
            runtime.Use("Resources", scope =>
            {
                InitializeLocalResources();
                scope.Defer("Local groups", () => ReleaseAll(DisposeLocalResources));
                InitializeScopeResources(scope);
                scope.Defer("Group experience", () => ReleaseAll(DisposeGroupExperience));
                scope.Defer("Hot update", DisposeHotUpdate);
                scope.Defer("Budget", () => DisposeBudgetExperience());
                ResetBudgetExperience();
                return Task.CompletedTask;
            }).Use("Lobby", InitializeLobby, () => Log("客户端挂起"), () => Log("客户端恢复"))
              .Use("Network", InitializeNetwork);
            // All showcase modules complete synchronously so independent scene entry is ready in Awake.
            var start = runtime.StartAsync();
            if (!start.IsCompleted)
            {
                runtime.Stop();
                throw new InvalidOperationException("Lobby modules must initialize synchronously in Awake.");
            }
            start.GetAwaiter().GetResult();
            BindSession();
            StartMemory();
            backdrops = new SkyportUI.Backdrops();
            ready = true;
            Log("体验大厅已就绪。所有示例只使用本机数据与回环 HTTP。");
        }

        private Task InitializeLobby(IClientContext scope)
        {
            scope.Defer("Tokens", ReleaseTokens);
            scope.Defer("Events", Events.Clear);
            scope.Defer("Channel", () => channelSession?.Dispose());
            scope.Defer("Optional Core", () => ReleaseAll(DisposeOptionalCore));
            scope.Defer("Effects", () => CloseHitScene());
            scope.Defer("Page generation", pageGeneration.Dispose);
            scope.Defer("Config shop", ClearShop);
            Ui = ShowcaseUi.Create(transform, "Showcase UI Root");
            var viewTemplates = new GameObject("Showcase UI templates");
            viewTemplates.SetActive(false);
            viewTemplates.transform.SetParent(transform, false);
            CreateUI<PackagedUIPage>("Home", PackagedUISystem.UILayer.Page, viewTemplates.transform);
            CreateUI<PackagedUIPage>("Inventory", PackagedUISystem.UILayer.Page, viewTemplates.transform);
            window = CreateUI<PackagedUIWindow>("Details", PackagedUISystem.UILayer.Window, viewTemplates.transform);
            settlement = CreateUI<StarResultWindow>(StarResultWindow.Key, PackagedUISystem.UILayer.Window, viewTemplates.transform);
            scope.Defer("Star flight", LeaveFlight);
            Destroy(viewTemplates);
            Ui.PresentPage("Home");

            var template = new GameObject("Pooled token template");
            template.transform.SetParent(transform, false);
            template.SetActive(false);
            tokenRoot = new GameObject("Token instances").transform;
            tokenRoot.SetParent(transform, false);
            pool = new GameObjectPool(template, tokenRoot, preload: 3, maxSize: 8);
            Machine.Configure(Flow.Running, onEnter: () => Log("FSM: 进入 Running"));
            Machine.AddTransitionGuard(Flow.Idle, Flow.Running, () => Coins >= 1);
            Machine.ChangeState(Flow.Idle);
            SubscribeCoins(true);
            SimulatedSDK = new ShowcaseSDK();
            channelSession = new ChannelSdkSession(SimulatedSDK);
            channelSession.Changed += OnChannelEvent;
            channelSession.Initialize();
            return Task.CompletedTask;
        }

        private Task InitializeNetwork(IClientContext scope)
        {
            scope.Defer("Server", () => server?.Dispose());
            scope.Defer("HTTP", () => ReleaseAll(DisposeLoopbackHttp));
            scope.Defer("HttpDNS", () => ReleaseAll(DisposeHttpDns));
            scope.Defer("Socket", CloseShowcaseSocket);
            scope.Defer("Auth", () => ReleaseAll(DisposeAuthExperience));
            scope.Defer("Coroutines", StopAllCoroutines);
            try { server = new ShowcaseServer(System.IO.Path.Combine(ShowcaseFiles.Root, "ShowcaseBundles")); }
            catch (Exception e) { Log("无法启动回环服务: " + e.Message); }
            return Task.CompletedTask;
        }

        private void Update()
        {
            if (disposed || runtime.State != ClientState.Running) return;
            memory?.Tick(Time.realtimeSinceStartupAsDouble);
            if (immersive && selected == JourneyTab && InTraining) backdrops.RequestTraining();
            Machine.Update(Time.deltaTime);
            UpdateShowcaseSocket();
            TickFlight(Time.unscaledDeltaTime);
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
        public GameObject SpawnToken()
        {
            var token = pool.Get();
            active.Add(token);
            Log("Pool.Get: entityId=" + token.GetEntityId());
            return token;
        }
        public void ReleaseToken()
        {
            if (active.Count == 0) return;
            var token = active[active.Count - 1];
            active.RemoveAt(active.Count - 1);
            Log("Pool.Release: entityId=" + token.GetEntityId());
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

        private void OnChannelEvent(ChannelSdkEvent result)
        {
            LastUserEvent = result.Kind;
            UserEventCount++;
            Log("GGUser: " + result.State + " / " + result.Kind + " / " + result.Message);
        }

        public bool LoggedIn => channelSession?.State == ChannelSdkState.LoggedIn;
        public bool ChannelBusy => channelSession?.IsBusy == true;

        public void Login(bool fail = false)
        {
            if (ChannelBusy || LoggedIn) return;
            SimulatedSDK.FailNextLogin = fail;
            channelSession.Login();
        }

        public void Logout() => channelSession.Logout();

        public void Pay(ChannelPaymentStatus result)
        {
            if (!LoggedIn || ChannelBusy) return;
            SimulatedSDK.NextPayment = result;
            channelSession.Pay(new ChannelPaymentOrder("demo-order", "demo-coins", 0));
        }

        private void OnDestroy()
        {
            sky?.Dispose();
            try { Shutdown(); }
            catch (AggregateException error) { Debug.LogException(error, this); }
        }

        internal void Shutdown()
        {
            if (disposed) return;
            disposed = true;
            ready = false;
#if !GG_DEMO_NO_DIAGNOSTICS
            Diagnostics.Close();
#endif
            CancelDemonstration();
            memory?.Dispose();
            stress.Clear();
            try { runtime.Dispose(); }
            finally
            {
                server = null;
                localResourceGroups = null;
                channelSession = null;
            }
        }

        private static void ReleaseAll(Action<ShowcaseCleanup> release)
        {
            var cleanup = new ShowcaseCleanup();
            release(cleanup);
            cleanup.ThrowIfFailed();
        }

        private void ReleaseTokens()
        {
            var cleanup = new ShowcaseCleanup();
            if (pool != null)
            {
                foreach (var token in active)
                    cleanup.Run("Active token", () => pool.Release(token));
                active.Clear();
                cleanup.Run("Token pool", pool.Clear);
            }
            cleanup.ThrowIfFailed();
        }
    }

    // One collector per shutdown. Keep the step name and the original exception for diagnostics.
    internal sealed class ShowcaseCleanup
    {
        private List<Exception> failures;

        public void Run(string step, Action release)
        {
            try { release(); }
            catch (Exception error)
            {
                failures ??= new List<Exception>();
                failures.Add(new InvalidOperationException(step + " cleanup failed.", error));
            }
        }

        public void LogFailures()
        {
            if (failures != null) Debug.LogException(new AggregateException("Showcase cleanup failed.", failures));
        }

        public void ThrowIfFailed()
        {
            if (failures != null) throw new AggregateException("Showcase cleanup failed.", failures);
        }
    }
}

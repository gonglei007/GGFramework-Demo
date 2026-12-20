#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Reflection;
using GGFramework.Core;
using UnityEngine;
using GGFramework.GGUser.Channels;
using PackagedUISystem = GGFramework.GGUI.UISystem;
using PackagedUIWindow = GGFramework.GGUI.UIWindow;

namespace GGFramework.Demo
{
    /// <summary>Real Play Mode checks; owns only the showcase it creates/destroys.</summary>
    public static class ShowcaseLifecycleChecks
    {
        public static IEnumerator Run(FrameworkShowcase demo, Action<bool, string> finished)
        {
            var passed = new List<string>();
            var errors = new List<string>();
            bool expectedLuaError = false;
            Application.LogCallback listener = (message, trace, type) =>
            {
                if (!expectedLuaError && (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
                    && !trace.Contains("UnityEditor.Search")) errors.Add(message + "\n" + trace);
            };
            Application.logMessageReceived += listener;
            var stack = new Stack<IEnumerator>();
            stack.Push(Exercise(demo, passed, value => expectedLuaError = value));
            Exception failure = null;
            while (stack.Count > 0)
            {
                object current = null;
                bool next;
                try { next = stack.Peek().MoveNext(); if (next) current = stack.Peek().Current; }
                catch (Exception e) { failure = e; break; }
                if (!next) { stack.Pop(); continue; }
                if (current is IEnumerator child) stack.Push(child);
                else yield return current;
            }
            Application.logMessageReceived -= listener;
            if (failure == null && errors.Count > 0) failure = new Exception("Unexpected runtime errors:\n" + string.Join("\n", errors));
            string header = "Unity=" + Application.unityVersion + "; platform=" + Application.platform + "; editor=" + Application.isEditor;
            finished(failure == null, header + "\n" + string.Join("\n", passed) + (failure == null ? "" : "\n" + failure));
        }

        private static void Check(bool condition, string name, List<string> passed, string evidence = "")
        {
            if (!condition) throw new Exception("FAIL: " + name + "; " + evidence);
            string line = "PASS: " + name + (evidence.Length == 0 ? "" : "; " + evidence);
            passed.Add(line);
            Debug.Log("[Showcase lifecycle] " + line);
        }

        private static IEnumerator Until(Func<bool> condition, string name)
        {
            float deadline = Time.realtimeSinceStartup + 15;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > deadline) throw new TimeoutException(name);
                yield return null;
            }
        }

        private static void LuaSource(FrameworkShowcase demo, string source)
        {
            typeof(FrameworkShowcase).GetField("luaSource", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(demo, source);
        }

        private static int OwnedBundles()
        {
            return AssetBundle.GetAllLoadedAssetBundles().Count(bundle => bundle.name == "showcaseconfig");
        }

        private static IEnumerator Exercise(FrameworkShowcase demo, List<string> passed, Action<bool> expectLuaError)
        {
            Check(demo != null, "Showcase initialized", passed);
            var ui = demo.Ui;
            var lobbyRoot = ui.transform.parent.gameObject;
            var events = demo.Events;
            Check(!demo.ChangeFlow(FrameworkShowcase.Flow.Running), "Guard rejects without coins", passed);
            demo.SubscribeCoins(false);
            demo.PublishCoin();
            Check(demo.Coins == 0, "Unsubscribed coin event has no effect", passed);
            demo.SubscribeCoins(true);
            demo.SubscribeCoins(true);
            demo.PublishCoin();
            Check(demo.Coins == 1 && events.SubscriberCount<FrameworkShowcase.CoinEvent>() == 1, "Restored subscription delivers once", passed);
            Check(demo.ChangeFlow(FrameworkShowcase.Flow.Running), "Guard permits after coin event", passed);
            Check(!demo.ChangeFlow(FrameworkShowcase.Flow.Running), "Repeated same-state entry rejected", passed);

            LuaSource(demo, "local coins = 128\nreturn 'Lua reward: ' .. (coins * 3)");
            demo.RunLua();
            Check(demo.LuaResult == "Lua reward: 384" && demo.Coins == 1, "Edited Lua rule returns value without changing C# coins", passed, demo.LuaResult);
            LuaSource(demo, "counter = (counter or 0) + 1; return tostring(counter)");
            demo.RunLua();
            Check(demo.LuaResult == "1", "First temporary Lua VM starts fresh", passed);
            demo.RunLua();
            Check(demo.LuaResult == "1", "Next temporary Lua VM has no prior globals", passed);
            LuaSource(demo, "local =");
            expectLuaError(true);
            demo.RunLua();
            expectLuaError(false);
            Check(demo.LuaResult.StartsWith("Lua 执行失败"), "Lua syntax error is reported", passed);
            LuaSource(demo, "local coins = 128\nreturn 'Lua reward: ' .. (coins * 2)");
            demo.RunLua();
            Check(demo.LuaResult == "Lua reward: 256", "Lua executes again after syntax error", passed);

            var source = Resources.Load<TextAsset>("FrameworkShowcase/Config");
            demo.LoadResource();
            yield return Until(() => !demo.ResourceBusy, "Initial resource load");
            var cached = demo.CachedResource;
            Check(cached != null && cached.refCount == 1, "First load owns one runtime copy", passed,
                "cached=" + (cached == null ? "null" : cached.refCount.ToString()) + ", status=" + demo.ResourceStatus);
            UnityEngine.Object owned = cached.assetObject;
            Check(!ReferenceEquals(source, owned), "Imported source and runtime copy differ", passed);
            demo.LoadResource();
            Check(ReferenceEquals(cached, demo.CachedResource) && cached.refCount == 2, "Second load retains the same cache identity", passed);
            demo.ReleaseResource();
            Check(cached.refCount == 1 && owned != null, "First release preserves other owner", passed);
            demo.ReleaseResource();
            yield return null;
            Check(demo.CachedResource == null && owned == null, "Final release removes cache and destroys runtime TextAsset", passed);
            Check(source != null && source.text.Length > 0, "Imported source survives runtime-copy release", passed);
            demo.LoadResource(true);
            yield return Until(() => !demo.ResourceBusy, "Missing resource");
            Check(demo.CachedResource == null && demo.ResourceStatus.Contains("不存在"), "Missing resource reaches failure terminal state", passed);
            demo.LoadResource();
            yield return Until(() => !demo.ResourceBusy, "Recovery after missing resource");
            Check(demo.CachedResource != null && demo.CachedResource.refCount == 1, "Normal resource reload works after missing asset", passed);

            int bundlesBefore = OwnedBundles();
            demo.LoadSampleBundle();
            yield return Until(() => !demo.BundleBusy, "Real sample Bundle");
            Check(demo.BundleResult.StartsWith("AssetBundle 加载成功"), "Real local Bundle reads configuration", passed);
            yield return null;
            yield return null;
            Check(OwnedBundles() == bundlesBefore, "Temporary Bundle loader leaves no additional sample Bundle", passed,
                "before=" + bundlesBefore + ", after=" + OwnedBundles());

            demo.OpenInventory();
            demo.ShowDetails();
            Check(demo.CurrentPage.Name == "Inventory" && demo.WindowShowing, "Owned page and window are active before close", passed);
            var pageBeforeClose = demo.CurrentPage;
            var windowBeforeClose = ui.GetWindow("Details");
            var foreignHost = new GameObject("Unrelated owner UI probe");
            var foreignUi = ShowcaseUi.Create(foreignHost.transform, "Independent UI root", tagRoot: false);
            var foreignTemplate = new GameObject("Independent window", typeof(RectTransform));
            foreignTemplate.SetActive(false);
            foreignTemplate.transform.SetParent(foreignHost.transform, false);
            foreignTemplate.AddComponent<PackagedUIWindow>();
            var foreignWindow = foreignUi.Create(PackagedUISystem.UILayer.Window, "Details", foreignTemplate);
            foreignUi.SetUIBase(PackagedUISystem.UILayer.Window, "Details", foreignWindow);
            foreignUi.ShowWindow("Details", global: true);
            demo.SpawnToken();
            demo.SpawnToken();
            var active = ((List<GameObject>)typeof(FrameworkShowcase).GetField("active", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(demo)).ToArray();
            var oldAsset = demo.CachedResource.assetObject;
            var badge = demo.SharedBadge;
            var pageCard = demo.VisiblePageCard;
            demo.LoadBudgetAsset("A");
            var budgetTexture = demo.BudgetTexture("A");
            var budgetCache = demo.BudgetCache;
            var budgetQueue = demo.BudgetRequests;
            var budgetLease = demo.EnqueueBudgetRequest("A");
            demo.PlayDemoEffects();
            var music = demo.DemoMusicSource;
            var musicClip = music.clip;
            demo.SelectShowcaseTab(FrameworkShowcase.ShopTab);
            yield return Until(() => demo.IconFor("kit") && demo.IconFor("gem"), "Shop icons before exit");
            var shopTexture = demo.IconFor("kit");
            demo.RunDemoSaveConflict();
            string saveDirectory = System.IO.Path.GetDirectoryName(demo.DemoSavePath);
            demo.LoadResource();
            demo.Login();
            yield return Until(() => demo.LoggedIn, "Channel login before exit");
            string channelUid = demo.SimulatedSDK.UID;
            demo.Logout();
            yield return Until(() => !demo.LoggedIn && !demo.ChannelBusy, "Channel logout before exit");
            Check(demo.LastUserEvent == ChannelSdkEventKind.LogoutSucceeded,
                "Channel SDK signs out before the showcase exits", passed);
            var address = new Uri(demo.ServerAddress);
            int background = demo.BackgroundCompletions;
            int coroutine = demo.CoroutineCompletions;
            int coins = demo.Coins;
            demo.RunBackground();
            demo.RunCoroutine();
            UnityEngine.Object.Destroy(demo.gameObject);
            yield return null;
            yield return null;
            Check(active.All(item => item == null), "Borrowed pool instances are destroyed with their owner", passed);
            Check(badge.refCount == 0 && !badge.assetObject && pageCard.refCount == 0 && !pageCard.assetObject,
                "Scope lobby shutdown releases the last badge and page handles", passed);
            Check(!shopTexture && demo.ShopHolds == 0 && demo.ShopPending == 0 && demo.IconHolds("kit") == 0, "Exit releases shop icon holds", passed);
            Check(music == null && musicClip == null && !System.IO.Directory.Exists(saveDirectory),
                "Exit releases audio and removes temporary save files", passed);
            Check(oldAsset == null && demo.CachedResource == null && demo.LocalHolds == 0,
                "Exit releases all exclusive showcase cache holds", passed);
            Check(budgetTexture == null && budgetCache.Count == 0 && budgetCache.PinnedBytes == 0,
                "Exit clears budget cache and destroys owned textures", passed);
            Check(budgetQueue.PendingCount == 0 && budgetQueue.ActiveCount == 0 && !budgetQueue.IsCurrent(budgetLease)
                && !demo.CompleteBudgetRequest(budgetLease), "Exit invalidates budget request leases", passed);
            Check(events.SubscriberCount<FrameworkShowcase.CoinEvent>() == 0, "Exit removes owned event subscriptions", passed);
            events.Publish(new FrameworkShowcase.CoinEvent { Amount = 7 });
            Check(demo.Coins == coins, "Publishing on retired bus cannot update old owner", passed);
            yield return new WaitForSecondsRealtime(0.5f);
            Check(demo.BackgroundCompletions == background && demo.CoroutineCompletions == coroutine,
                "Late background/coroutine results cannot update destroyed owner", passed);
            bool connected = false;
            try { using (var socket = new TcpClient()) { socket.Connect(address.Host, address.Port); connected = true; } }
            catch (SocketException) { }
            Check(!connected, "Exit closes the loopback listener", passed);
            Check(ui == null && lobbyRoot == null, "Exit destroys the owned GGUI instance and its root", passed);
            Check(pageBeforeClose == null && windowBeforeClose == null, "Exit destroys the owned page and window", passed);
            Check(foreignUi && foreignWindow && foreignWindow.IsShowing() &&
                ReferenceEquals(foreignUi.GetWindow("Details"), foreignWindow),
                "Exit preserves another owner's UI registration", passed);
            UnityEngine.Object.Destroy(foreignHost);

            var reopenedHost = new GameObject("Reopened showcase lifecycle probe");
            var reopened = reopenedHost.AddComponent<FrameworkShowcase>();
            yield return null;
            Check(reopened.CurrentPage != null && reopened.CurrentPage.Name == "Home", "Showcase can reopen in the same Play Mode session", passed);
            Check(reopened.BudgetCache.Count == 0 && reopened.BudgetRequests.PendingCount == 0 && reopened.BudgetRequestCreations == 0,
                "Reopened budget state starts empty", passed);
            var reopenedUi = reopened.Ui;
            var page = reopenedUi.GetPage("Home");
            Check(page.transform.IsChildOf(reopened.transform), "Reopened UI stays under its owner root", passed);
            Check(!reopened.LoggedIn && reopened.UserEventCount == 1 &&
                reopened.LastUserEvent == ChannelSdkEventKind.Initialized,
                "Reopened showcase starts with a fresh signed-out channel SDK", passed);
            reopened.Login();
            yield return Until(() => reopened.LoggedIn, "Channel login after reopening");
            Check(reopened.LastUserEvent == ChannelSdkEventKind.LoginSucceeded && reopened.UserEventCount == 2 &&
                reopened.SimulatedSDK.UID == channelUid,
                "Reopened showcase logs in once with the saved channel UID", passed);
            reopened.PublishCoin();
            Check(reopened.Coins == 1 && reopened.Events.SubscriberCount<FrameworkShowcase.CoinEvent>() == 1,
                "Reopened owner has exactly one coin subscription", passed);
            UnityEngine.Object.Destroy(reopenedHost);
            yield return null;
            yield return null;
            Check(reopenedUi == null && page == null,
                "Second exit destroys the new GGUI instance and its page", passed);
        }

#if !UNITY_EDITOR
        internal static void RunFromPlayerArgs(FrameworkShowcase demo, string[] args)
        {
            Application.runInBackground = true;
            string output = Path.Combine(Application.persistentDataPath, "GGFrameworkShowcase", "lifecycle");
            int index = Array.IndexOf(args, "--showcase-output");
            if (index >= 0 && index + 1 < args.Length) output = args[index + 1];
            Directory.CreateDirectory(output);
            MainThreadDispatcher.Instance.StartCoroutine(Run(demo, (success, report) =>
            {
                File.WriteAllText(Path.Combine(output, "lifecycle-results.txt"), (success ? "SUCCESS\n" : "FAILURE\n") + report);
                Application.Quit(success ? 0 : 1);
            }));
        }
#endif
    }
}
#endif

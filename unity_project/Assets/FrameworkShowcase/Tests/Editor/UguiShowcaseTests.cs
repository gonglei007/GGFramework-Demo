using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace GGFramework.Demo.Tests
{
    public class UguiShowcaseTests
    {
        const string DemoScene = "Assets/FrameworkShowcase/Scenes/UguiDemo.unity";
        const string LobbyScene = "Assets/FrameworkShowcase/Scenes/FrameworkShowcase.unity";
        private const string OwnsLobbyKey = "GGFramework.Demo.ShowcaseTests.OwnsLobby";

        private static void OpenLobby()
        {
            var lobby = EditorSceneManager.OpenScene(LobbyScene, OpenSceneMode.Additive);
            SessionState.SetBool(OwnsLobbyKey, true);
            SceneManager.SetActiveScene(lobby);
        }

        [Test]
        public void ShowcaseAuthAndHttpUseTheHostJsonParser()
        {
            var server = System.Type.GetType("GGFramework.Demo.ShowcaseServer, Assembly-CSharp", true);
            var parse = server.GetMethod("ReadJsonObject", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(parse.Invoke(null, new object[] { "{\"code\":200}" }), Is.Not.Null);
            Assert.That(parse.Invoke(null, new object[] { "[]" }), Is.Null);
            Assert.That(parse.Invoke(null, new object[] { "{\"code\":" }), Is.Null);
        }

        [Test]
        public void LegacyDataRowsKeepTheirLuaCompatibleShape()
        {
            var dataSystem = System.Type.GetType("DataSystem, Assembly-CSharp", true);
            var parse = dataSystem.GetMethod("ParseTableText", BindingFlags.Static | BindingFlags.NonPublic);
            var result = (IDictionary)parse.Invoke(null, new object[] {
                "acceptance-table", "[{\"ID\":5,\"date\":\"2026-12-09T00:00:00Z\",\"values\":[{\"ok\":true},null]}]"
            });
            var row = result["5"];
            Assert.That(row.GetType().FullName, Is.EqualTo("SimpleJson.JsonObject"));
            var item = row.GetType().GetProperty("Item", new[] { typeof(string) });
            Assert.That(item.GetValue(row, new object[] { "date" }), Is.EqualTo("2026-12-09T00:00:00Z"));
            var values = (IList)item.GetValue(row, new object[] { "values" });
            Assert.That(values[0].GetType().FullName, Is.EqualTo("SimpleJson.JsonObject"));
            Assert.That(values[1], Is.Null);
        }

        [UnityTest]
        public IEnumerator DemoSceneRunsTheFrameworkFlowInPlayMode()
        {
            Assert.That(GameObject.FindWithTag("UIRoot"), Is.Null, "Run this test in an empty scene.");
            Assert.That(SceneManager.GetSceneByPath(LobbyScene).isLoaded, Is.False, "Close the showcase scene before running this test.");
            OpenLobby();
            yield return new EnterPlayMode();
            yield return null;
            var navigation = System.Type.GetType("GGFramework.Demo.ShowcaseUguiNavigation, Assembly-CSharp", true);
            navigation.GetMethod("Open").Invoke(null, null);
            yield return WaitForScene(DemoScene);

            var root = GameObject.FindWithTag("UIRoot").transform;
            var page = root.Find("Page");
            var home = page.Find("Home(Clone)");
            var details = page.Find("Details(Clone)");
            var window = root.Find("Window/Inventory(Clone)");
            var dialog = root.Find("Dialog/UIDialog(Clone)");
            var loading = root.Find("Loading/UILoading(Clone)");
            var waiting = root.Find("Waiting/UIWaiting(Clone)");
            Assert.That(root.GetComponent<Canvas>(), Is.Not.Null);
            Assert.That(home.gameObject.activeInHierarchy, Is.True);
            Assert.That(window.GetComponent<RectTransform>().anchorMin.x, Is.EqualTo(.57f).Within(.001f));

            // Give a Page child a sorting override higher than any framework layer.
            var nested = new GameObject("Page override", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            nested.transform.SetParent(home, false);
            nested.overrideSorting = true;
            nested.sortingOrder = 30000;
            var systemType = System.Type.GetType("GGFramework.GGUI.UISystem, GGFramework.GGUI.Runtime", true);
            var pageType = System.Type.GetType("GGFramework.GGUI.UIPage, GGFramework.GGUI.Runtime", true);
            Assert.That(home.GetComponent(pageType), Is.Not.Null);
            var system = Object.FindFirstObjectByType(systemType);
            var pageLayer = System.Enum.Parse(systemType.GetNestedType("UILayer"), "Page");
            systemType.GetMethod("RefreshLayerOrder").Invoke(system, new[] { pageLayer });
            Assert.That(nested.sortingOrder, Is.LessThan(dialog.GetComponentInParent<Canvas>().sortingOrder));

            Press(home, "Open local window");
            Assert.That(window.gameObject.activeInHierarchy, Is.True);
            Press(home, "Open dialog");
            Assert.That(dialog.gameObject.activeInHierarchy, Is.True);
            var scope = dialog.GetComponent("ModalFocusScope");
            Assert.That(scope, Is.Not.Null);
            Assert.That((bool)scope.GetType().GetMethod("Handle", BindingFlags.Public | BindingFlags.Static)
                .Invoke(null, new object[] { KeyCode.Escape, false }), Is.True);
            Assert.That(dialog.gameObject.activeInHierarchy, Is.False);
            Assert.That(home.Find("Status").GetComponent<Text>().text, Does.EndWith("Cancel"));

            Press(home, "Open dialog");
            Press(dialog, "Content/ContainerButtons/ButtonYes");
            Assert.That(home.Find("Status").GetComponent<Text>().text, Does.EndWith("Yes"));
            Press(home, "Open dialog");
            systemType.GetMethod("PresentPage").Invoke(system, new object[] { "Details", true, null });
            Assert.That(home.gameObject.activeInHierarchy, Is.False);
            Assert.That(window.gameObject.activeInHierarchy, Is.False);
            Assert.That(dialog.gameObject.activeInHierarchy, Is.False);
            Assert.That(details.gameObject.activeInHierarchy, Is.True);
            Press(details, "Back to home");
            Assert.That(home.gameObject.activeInHierarchy, Is.True);

            Press(home, "Show loading");
            Assert.That(loading.gameObject.activeInHierarchy, Is.True);
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(loading.GetComponentInChildren<Slider>().normalizedValue, Is.GreaterThan(0));
            yield return new WaitForSecondsRealtime(1.5f);
            Assert.That(loading.gameObject.activeInHierarchy, Is.False);

            Press(home, "Show waiting");
            Assert.That(waiting.gameObject.activeInHierarchy, Is.True);
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(waiting.Find("Status").gameObject.activeInHierarchy, Is.True);
            yield return new WaitForSecondsRealtime(1.1f);
            Assert.That(waiting.gameObject.activeInHierarchy, Is.False);
            navigation.GetMethod("ReturnToStartup").Invoke(null, null);
            yield return WaitForScene("Assets/FrameworkShowcase/Scenes/ClientStartup.unity");
            Assert.That(GameObject.FindWithTag("UIRoot"), Is.Null);
            var review = System.Type.GetType("GGFramework.Demo.ShowcaseUguiSmoke, Assembly-CSharp", true);
            var evidence = new System.Collections.Generic.List<string>();
            yield return (IEnumerator)review.GetMethod("Exercise").Invoke(null, new object[] { evidence });
            Assert.That(evidence, Has.Count.GreaterThanOrEqualTo(14));
            Assert.That(evidence, Is.SupersetOf(new[]
            {
                "PASS: Visible focus outline marks the selected dialog button without intercepting input",
                "PASS: Tab moves the focus outline to the next modal button",
                "PASS: Shift+Tab returns the focus outline to the original modal button",
                "PASS: Closing a modal returns the focus outline to the invoking button"
            }));
            System.IO.File.WriteAllLines("Logs/showcase-ugui-editor.txt", evidence);
            yield return new ExitPlayMode();
        }

        private static IEnumerator WaitForScene(string path)
        {
            float deadline = Time.realtimeSinceStartup + 8;
            while (SceneManager.GetActiveScene().path != path && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(path));
            yield return null;
        }

        [UnityTest]
        public IEnumerator ResourceGroupsLoadInParallelAndKeepSharedAssetUntilLastRelease()
        {
            Assert.That(GameObject.FindWithTag("UIRoot"), Is.Null, "Run this test in an empty scene.");
            Assert.That(SceneManager.GetSceneByPath(LobbyScene).isLoaded, Is.False, "Close the showcase scene before running this test.");
            var fixture = System.IO.Path.Combine(Application.streamingAssetsPath, "ShowcaseBundles", "showcasegroups-dependency");
            if (!System.IO.File.Exists(fixture))
                Assert.Ignore("Build Sample Bundles before running the resource group integration test.");
            OpenLobby();
            yield return new EnterPlayMode();
            yield return null;
            yield return ExerciseResourceGroups();
            yield return new ExitPlayMode();
        }

        private static IEnumerator ExerciseResourceGroups()
        {
            var type = System.Type.GetType("GGFramework.Demo.FrameworkShowcase, Assembly-CSharp", true);
            var showcase = Object.FindFirstObjectByType(type);
            Assert.That(showcase, Is.Not.Null);
            bool Flag(string name) => (bool)type.GetProperty(name).GetValue(showcase);
            string Report() => (string)type.GetProperty("GroupReport").GetValue(showcase);

            for (int run = 0; run < 2; run++)
            {
                type.GetMethod("StartGroupExperience").Invoke(showcase, null);
                yield return WaitUntilGroupsIdle(() => Flag("GroupsBusy"));
                Assert.That(Flag("GroupsLoaded"), Is.True, Report());
                Assert.That(Flag("BothGroupBatchesPending"), Is.True, Report());
                type.GetMethod("ReleaseLobbyGroup").Invoke(showcase, null);
                yield return WaitUntilGroupsIdle(() => Flag("GroupsBusy"));
                Assert.That(Flag("LobbyReleaseVerified"), Is.True, Report());
                type.GetMethod("ReleaseRoomGroup").Invoke(showcase, null);
                yield return WaitUntilGroupsIdle(() => Flag("GroupsBusy"));
                Assert.That(Flag("RoomReleaseVerified"), Is.True, Report());
            }
        }

        private static IEnumerator WaitUntilGroupsIdle(System.Func<bool> busy)
        {
            float deadline = Time.realtimeSinceStartup + 20;
            while (busy() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(busy(), Is.False, "Resource group exercise timed out.");
        }

        [UnityTest]
        public IEnumerator WebSocketEchoPushAndReconnectThroughLoopback()
        {
            Assert.That(GameObject.FindWithTag("UIRoot"), Is.Null, "Run this test in an empty scene.");
            Assert.That(SceneManager.GetSceneByPath(LobbyScene).isLoaded, Is.False, "Close the showcase scene before running this test.");
            OpenLobby();
            yield return new EnterPlayMode();
            yield return null;
            yield return ExerciseWebSocket();
            yield return new ExitPlayMode();
        }

        private static IEnumerator ExerciseWebSocket()
        {
            var type = System.Type.GetType("GGFramework.Demo.FrameworkShowcase, Assembly-CSharp", true);
            var showcase = Object.FindFirstObjectByType(type);
            Assert.That(showcase, Is.Not.Null);
            T Read<T>(string name) => (T)type.GetProperty(name).GetValue(showcase);
            void Call(string name, params object[] args) => type.GetMethod(name).Invoke(showcase, args);

            Call("OpenShowcaseSocket");
            yield return AwaitSocket(() => Read<bool>("SocketConnected") && Read<int>("SocketPushCount") >= 1);
            int first = Read<int>("SocketConnectionId");
            Assert.That(first, Is.GreaterThan(0));
            Call("SendShowcaseSocketEcho", "你好 WebSocket");
            yield return AwaitSocket(() => Read<string>("SocketEcho") == "你好 WebSocket");
            Call("RequestShowcaseSocketPush");
            yield return AwaitSocket(() => Read<string>("SocketPush") == "server push");
            int pushes = Read<int>("SocketPushCount");

            Call("DropShowcaseSocketFromServer");
            yield return AwaitSocket(() => Read<int>("SocketDisconnects") == 1 &&
                Read<bool>("SocketConnected") && Read<int>("SocketConnectionId") != first &&
                Read<int>("SocketPushCount") > pushes);
            Call("SendShowcaseSocketEcho", "after reconnect");
            yield return AwaitSocket(() => Read<string>("SocketEcho") == "after reconnect");
            Call("CloseShowcaseSocket");
            yield return new WaitForSecondsRealtime(1);
            Assert.That(Read<bool>("SocketConnected"), Is.False);
            Assert.That(Read<string>("SocketStatus"), Is.EqualTo("已断开"));
        }

        private static IEnumerator AwaitSocket(System.Func<bool> ready)
        {
            float deadline = Time.realtimeSinceStartup + 12;
            while (!ready() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(ready(), Is.True, "The WebSocket step timed out.");
        }

        [UnityTest]
        public IEnumerator GameServerAuthRefreshesThenRelogsAndRevokesSession()
        {
            Assert.That(GameObject.FindWithTag("UIRoot"), Is.Null, "Run this test in an empty scene.");
            Assert.That(SceneManager.GetSceneByPath(LobbyScene).isLoaded, Is.False, "Close the showcase scene before running this test.");
            OpenLobby();
            yield return new EnterPlayMode();
            yield return null;
            yield return ExerciseGameServerAuth();
            yield return new ExitPlayMode();
        }

        private static IEnumerator ExerciseGameServerAuth()
        {
            var type = System.Type.GetType("GGFramework.Demo.FrameworkShowcase, Assembly-CSharp", true);
            var showcase = Object.FindFirstObjectByType(type);
            Assert.That(showcase, Is.Not.Null);
            T Read<T>(string name) => (T)type.GetProperty(name).GetValue(showcase);
            void Call(string name, params object[] args) => type.GetMethod(name).Invoke(showcase, args);

            int SessionCreated() => Read<bool>("AuthServerSessionActive") ? 1 : 0;
            IEnumerator AwaitAuth(string step, int requests, System.Func<int> completed)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var budget = new AuthBudget(requests);
                double last = 0, maxGap = 0;
                while (Read<bool>("AuthBusy"))
                {
                    double now = clock.Elapsed.TotalSeconds;
                    maxGap = System.Math.Max(maxGap, now - last);
                    last = now;
                    if (!budget.CanWait(now, completed())) break;
                    yield return null;
                }

                string timing = $"[AuthTiming] step={step} elapsedMs={clock.ElapsedMilliseconds} " +
                    $"maxBusyGapMs={(int)(maxGap * 1000)} completed={completed()} requests={requests} " +
                    $"profiles={Read<int>("AuthProfileReads")} unauthorized={Read<int>("AuthUnauthorizedResponses")} " +
                    $"refreshed={Read<int>("AuthRefreshSuccesses")} rejected={Read<int>("AuthRefreshFailures")}";
                Debug.Log(timing);
                Assert.That(Read<bool>("AuthBusy"), Is.False, timing);
            }

            Call("LoginToShowcaseGameServer");
            yield return AwaitAuth("login", 2, SessionCreated);
            Assert.That(Read<bool>("AuthSignedIn"), Is.True, Read<string>("AuthStatus"));
            Assert.That(Read<bool>("AuthServerSessionActive"), Is.True);
            Assert.That(Read<int>("AuthProfileReads"), Is.EqualTo(1));
            int initialGeneration = Read<int>("AuthGeneration");
            Assert.That(initialGeneration, Is.GreaterThan(0));

            Call("ExpireShowcaseGameToken", false);
            yield return AwaitAuth("renew", 3, () => Read<int>("AuthUnauthorizedResponses") + Read<int>("AuthRefreshSuccesses"));
            Assert.That(Read<bool>("AuthSignedIn"), Is.True, Read<string>("AuthStatus"));
            Assert.That(Read<int>("AuthUnauthorizedResponses"), Is.EqualTo(1));
            Assert.That(Read<int>("AuthRefreshSuccesses"), Is.EqualTo(1));
            Assert.That(Read<int>("AuthProfileReads"), Is.EqualTo(2));
            int refreshedGeneration = Read<int>("AuthGeneration");
            Assert.That(refreshedGeneration, Is.GreaterThan(initialGeneration));

            Call("ExpireShowcaseGameToken", true);
            yield return AwaitAuth("reject", 2, () => Read<int>("AuthUnauthorizedResponses") - 1);
            Assert.That(Read<bool>("AuthSignedIn"), Is.False);
            Assert.That(Read<bool>("AuthNeedsLogin"), Is.True, Read<string>("AuthStatus"));
            Assert.That(Read<bool>("AuthServerSessionActive"), Is.False);
            Assert.That(Read<int>("AuthUnauthorizedResponses"), Is.EqualTo(2));
            Assert.That(Read<int>("AuthRefreshFailures"), Is.EqualTo(1));
            Assert.That(Read<int>("AuthProfileReads"), Is.EqualTo(2), "Rejected refresh must not retry the profile.");

            Call("LoginToShowcaseGameServer");
            yield return AwaitAuth("relogin", 2, SessionCreated);
            Assert.That(Read<bool>("AuthSignedIn"), Is.True, Read<string>("AuthStatus"));
            Assert.That(Read<bool>("AuthNeedsLogin"), Is.False);
            Assert.That(Read<int>("AuthGeneration"), Is.GreaterThan(refreshedGeneration));
            Assert.That(Read<int>("AuthProfileReads"), Is.EqualTo(3));

            Call("LogoutFromShowcaseGameServer");
            yield return AwaitAuth("logout", 1, () => 0);
            Assert.That(Read<bool>("AuthLogoutConfirmed"), Is.True, Read<string>("AuthStatus"));
            Assert.That(Read<bool>("AuthSignedIn"), Is.False);
            Assert.That(Read<bool>("AuthServerSessionActive"), Is.False);
            Call("ReadShowcaseGameProfile");
            Assert.That(Read<bool>("AuthBusy"), Is.False);
            Assert.That(Read<int>("AuthProfileReads"), Is.EqualTo(3));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FailedDownloadRequiresNewRequestsAndCannotExceedTheTotalLimit(bool package)
        {
            var type = System.Type.GetType("GGFramework.Demo.ShowcaseSmoke, Assembly-CSharp", true);
            var method = type.GetMethod("WaitForExhaustion", BindingFlags.Static | BindingFlags.NonPublic);
            double now = 0;
            int count = 1;
            bool failed = false;
            IEnumerator Probe() => (IEnumerator)method.Invoke(null, new object[] {
                new System.Func<int>(() => count), new System.Func<bool>(() => failed),
                new System.Func<double>(() => now), package
            });
            var slow = Probe();
            var stalled = Probe();
            var capped = Probe();
            Assert.IsTrue(slow.MoveNext());
            Assert.IsTrue(stalled.MoveNext());
            Assert.IsTrue(capped.MoveNext());
            for (count = 2; count <= 4; count++)
            {
                now += 9;
                Assert.IsTrue(slow.MoveNext());
                Assert.IsTrue(capped.MoveNext());
            }
            count = 4;
            Assert.Throws<System.TimeoutException>(() => stalled.MoveNext());
            failed = true;
            Assert.IsFalse(slow.MoveNext());
            now = 40;
            Assert.Throws<System.TimeoutException>(() => capped.MoveNext());
        }

        [Test]
        public void MergedRecoveryRequiresProgressAndHasAHardLimit()
        {
            var type = System.Type.GetType("GGFramework.Demo.FrameworkShowcase, Assembly-CSharp", true);
            var test = type.GetMethod("RecoveryWithinBudget", BindingFlags.Static | BindingFlags.NonPublic);
            bool Within(double total, double idle) => (bool)test.Invoke(null, new object[] { total, idle });
            Assert.IsFalse(Within(15, 15));
            Assert.IsTrue(Within(16, 4));
            Assert.IsFalse(Within(27, 15));
            Assert.IsFalse(Within(30, 1));
        }

        [Test]
        public void EditorAsyncCheckAllowsOneLongFrameButHasAHardLimit()
        {
            var type = System.Type.GetType("GGFramework.Demo.ShowcaseSmoke, Assembly-CSharp", true);
            var wait = type.GetMethod("CanWaitForAsync", BindingFlags.Static | BindingFlags.NonPublic);
            bool CanWait(double elapsed, double gap) => (bool)wait.Invoke(null, new object[] { elapsed, gap });
            Assert.IsFalse(CanWait(15, 0.1));
            Assert.IsTrue(CanWait(15.029, 15.029));
            Assert.IsFalse(CanWait(21, 6));
            Assert.IsFalse(CanWait(30, 31));
        }

        [Test]
        public void AsyncSmokeReplaysStalledPlayerFrameWithoutMaskingMissingOrDuplicateCallbacks()
        {
            var type = System.Type.GetType("GGFramework.Demo.ShowcaseSmoke, Assembly-CSharp", true);
            var method = type.GetMethod("AwaitCallbacks", BindingFlags.Static | BindingFlags.NonPublic);
            double now = 0;
            int background = 0, coroutine = 0;
            System.Collections.IEnumerator Probe() => (System.Collections.IEnumerator)method.Invoke(null,
                new object[] { (System.Func<double>)(() => now), (System.Func<int>)(() => background),
                    (System.Func<int>)(() => coroutine) });
            var wait = Probe();
            Assert.IsTrue(wait.MoveNext());
            now = 15.029;
            background = 1;
            Assert.IsTrue(wait.MoveNext());
            coroutine = 1;
            Assert.IsFalse(wait.MoveNext());
            now = 0;
            coroutine = 0;
            wait = Probe();
            Assert.IsTrue(wait.MoveNext());
            now = 16;
            Assert.IsTrue(wait.MoveNext());
            now = 30;
            Assert.Throws<System.TimeoutException>(() => wait.MoveNext());
            background = 2;
            Assert.Throws<System.InvalidOperationException>(() => Probe().MoveNext());
        }

        // One 12s window per request. Only a new server milestone starts a fresh window.
        private sealed class AuthBudget
        {
            private readonly int requests;
            private int progress;
            private double deadline = 12;

            public AuthBudget(int requests) => this.requests = requests;

            public bool CanWait(double elapsed, int completed)
            {
                if (elapsed >= deadline || elapsed >= 12 * requests) return false;
                if (completed > progress && completed < requests)
                {
                    progress = completed;
                    deadline = elapsed + 12;
                }
                return true;
            }
        }

        [Test]
        public void AuthBudgetRequiresTimelyProgressAndCannotRecycleMilestones()
        {
            var renew = new AuthBudget(3);
            Assert.IsTrue(renew.CanWait(9, 1));
            Assert.IsTrue(renew.CanWait(17, 2));
            Assert.IsTrue(renew.CanWait(23, 1));
            Assert.IsTrue(renew.CanWait(26, 2));
            Assert.IsFalse(renew.CanWait(29, 2));
            Assert.IsFalse(new AuthBudget(2).CanWait(12, 1), "Late progress cannot revive a timeout.");
            var logout = new AuthBudget(1);
            Assert.IsTrue(logout.CanWait(11, 1));
            Assert.IsFalse(logout.CanWait(12, 1));
        }

        [Test]
        public void LegacyLauncherRetainsTheSerializedUiController()
        {
            const string launcherPath = "Assets/Launcher/Main.unity";
            const string frameworkPath = "Assets/Publish/Prefab/GGFramework.prefab";
            var controller = System.Type.GetType("UISystem, Assembly-CSharp", true);
            var framework = AssetDatabase.LoadAssetAtPath<GameObject>(frameworkPath);
            Assert.That(framework, Is.Not.Null);
            var prefabController = framework.GetComponentInChildren(controller, true);
            Assert.That(prefabController, Is.Not.Null);

            var scene = SceneManager.GetSceneByPath(launcherPath);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(launcherPath, OpenSceneMode.Additive);
            try
            {
                var root = System.Array.Find(scene.GetRootGameObjects(), candidate =>
                    candidate.GetComponentInChildren(controller, true) != null);
                Assert.That(root, Is.Not.Null);
                var sceneController = root.GetComponentInChildren(controller, true);
                Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(sceneController), Is.EqualTo(prefabController));
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [UnityTest]
        public IEnumerator PageGenerationDropsLateLoadsAfterSwitchingInBothDirections()
        {
            Assert.That(GameObject.FindWithTag("UIRoot"), Is.Null, "Run this test in an empty scene.");
            Assert.That(SceneManager.GetSceneByPath(LobbyScene).isLoaded, Is.False, "Close the showcase scene before running this test.");
            OpenLobby();
            yield return new EnterPlayMode();
            yield return null;
            yield return ExercisePageLoadRace();
            yield return new ExitPlayMode();
        }

        private static IEnumerator ExercisePageLoadRace()
        {
            var type = System.Type.GetType("GGFramework.Demo.FrameworkShowcase, Assembly-CSharp", true);
            var demo = Object.FindFirstObjectByType(type);
            Assert.That(demo, Is.Not.Null);
            T Read<T>(string property) => (T)type.GetProperty(property).GetValue(demo);
            string[] pages = { "Inventory", "Home" };
            for (int i = 0; i < pages.Length; i++)
            {
                type.GetMethod("RunPageLoadRace").Invoke(demo, null);
                Assert.That(Read<bool>("PageLoadBusy"), Is.True);
                float deadline = Time.realtimeSinceStartup + 10;
                while (Read<bool>("PageLoadBusy") && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(Read<bool>("PageLoadBusy"), Is.False, "Page loads did not finish.");
                var page = type.GetProperty("CurrentPage").GetValue(demo);
                Assert.That(page.GetType().FullName, Is.EqualTo("GGFramework.GGUI.UIPage"));
                Assert.That(page.GetType().GetProperty("Name").GetValue(page), Is.EqualTo(pages[i]));
                Assert.That(Read<string>("PageLoadedContent"), Does.StartWith(pages[i]));
                Assert.That(Read<int>("PageResultsApplied"), Is.EqualTo(i + 1));
                Assert.That(Read<int>("PageResultsIgnored"), Is.EqualTo(i + 1));
            }
        }

        [UnityTearDown]
        public IEnumerator RestoreScene()
        {
            if (Application.isPlaying) yield return new ExitPlayMode();
            // Fixture fields may be recreated during the Play Mode domain reload.
            if (SessionState.GetBool(OwnsLobbyKey, false))
            {
                var lobby = SceneManager.GetSceneByPath(LobbyScene);
                if (lobby.IsValid() && lobby.isLoaded) EditorSceneManager.CloseScene(lobby, true);
                SessionState.EraseBool(OwnsLobbyKey);
            }
        }

        private static void Press(Transform owner, string path) =>
            owner.Find(path).GetComponent<Button>().onClick.Invoke();
    }
}


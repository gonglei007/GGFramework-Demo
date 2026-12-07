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
            var systemType = System.Type.GetType("GGFramework.GGUI.UISystem, Assembly-CSharp", true);
            var pageType = System.Type.GetType("GGFramework.GGUI.UIPage, Assembly-CSharp", true);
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
            navigation.GetMethod("ReturnToLobby").Invoke(null, null);
            yield return WaitForScene(LobbyScene);
            Assert.That(GameObject.FindWithTag("UIRoot").name, Is.EqualTo("Showcase UI Root"));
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
            var fixture = System.IO.Path.Combine(Application.streamingAssetsPath, "ShowcaseBundles", "groups-manifest.json");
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
                Assert.That(Flag("BothGroupBatchesPending"), Is.True, Report());
                yield return WaitUntilGroupsIdle(() => Flag("GroupsBusy"));
                Assert.That(Flag("GroupsLoaded"), Is.True, Report());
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


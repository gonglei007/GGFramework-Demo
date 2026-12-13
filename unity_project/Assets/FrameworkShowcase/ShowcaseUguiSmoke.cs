using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using GGFramework.GGUI.UGUI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using PackagedSystem = GGFramework.GGUI.UISystem;
using PackagedPage = GGFramework.GGUI.UIPage;

namespace GGFramework.Demo
{
    public sealed class ShowcaseUguiSmoke : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartSmoke()
        {
            if (!Array.Exists(Environment.GetCommandLineArgs(), arg => arg == "--showcase-ugui")) return;
            var host = new GameObject("GGUI showcase smoke");
            DontDestroyOnLoad(host);
            Application.runInBackground = true;
            host.AddComponent<ShowcaseUguiSmoke>().StartCoroutine(Run());
        }

        private static IEnumerator Run()
        {
            var checks = new List<string>();
            bool success = false;
            string report = "";
            yield return ShowcaseSmoke.RunExercise(Exercise(checks), checks, (passed, text) =>
            {
                success = passed;
                report = text;
            });
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "--showcase-output");
            var folder = index >= 0 ? args[index + 1] : Application.persistentDataPath;
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "showcase-ugui-player.txt"), (success ? "SUCCESS\n" : "FAILURE\n") + report);
            Application.Quit(success ? 0 : 1);
        }

        public static IEnumerator Exercise(List<string> checks)
        {
            ShowcaseUguiNavigation.Open();
            yield return ShowcaseSmoke.Until(() => SceneManager.GetActiveScene().path == ShowcaseUguiNavigation.ScenePath,
                "Enter UGUI scene");
            yield return null;

            var host = FindFirstObjectByType<PackagedSystem>();
            var root = GameObject.FindWithTag("UIRoot").transform;
            var home = root.Find("Page/Home(Clone)");
            var details = root.Find("Page/Details(Clone)");
            var window = root.Find("Window/Inventory(Clone)");
            var dialog = root.Find("Dialog/UIDialog(Clone)");
            var waiting = root.Find("Waiting/UIWaiting(Clone)");
            var loading = root.Find("Loading/UILoading(Clone)");
            ShowcaseSmoke.Check(host && host.GetType().Assembly.GetName().Name == "GGFramework.GGUI.Runtime" &&
                home.GetComponent<PackagedPage>(), "UGUI scene binds the packaged runtime", checks);

            var nested = new GameObject("Sorting fixture", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            nested.transform.SetParent(home, false);
            nested.overrideSorting = true;
            nested.sortingOrder = 30000;
            host.RefreshLayerOrder(PackagedSystem.UILayer.Page);
            ShowcaseSmoke.Check(nested.sortingOrder < dialog.GetComponentInParent<Canvas>().sortingOrder,
                "Dialog Canvas stays above an overridden Page Canvas", checks);

            Press(home, "Open local window");
            ShowcaseSmoke.Check(window.gameObject.activeInHierarchy, "Current page opens its local window", checks);
            var prior = home.Find("Open dialog").gameObject;
            EventSystem.current.SetSelectedGameObject(prior);
            Press(home, "Open dialog");
            yield return null;
            yield return null;
            ShowcaseSmoke.Check(dialog.gameObject.activeInHierarchy &&
                EventSystem.current.currentSelectedGameObject.transform.IsChildOf(dialog),
                "Modal dialog takes the existing EventSystem focus", checks);
            var initial = EventSystem.current.currentSelectedGameObject;
            var outline = initial.GetComponentInChildren<UGUIFocusRing>();
            ShowcaseSmoke.Check(outline && outline.isActiveAndEnabled && !outline.raycastTarget,
                "Visible focus outline marks the selected dialog button without intercepting input", checks);

            bool tab = ModalFocusScope.Handle(KeyCode.Tab);
            yield return null;
            yield return null;
            var next = EventSystem.current.currentSelectedGameObject;
            ShowcaseSmoke.Check(tab && next != initial && next.transform.IsChildOf(dialog) &&
                next.GetComponentInChildren<UGUIFocusRing>() == outline,
                "Tab moves the focus outline to the next modal button", checks);

            bool reverse = ModalFocusScope.Handle(KeyCode.Tab, reverse: true);
            yield return null;
            yield return null;
            ShowcaseSmoke.Check(reverse && EventSystem.current.currentSelectedGameObject == initial &&
                initial.GetComponentInChildren<UGUIFocusRing>() == outline,
                "Shift+Tab returns the focus outline to the original modal button", checks);

            bool handled = ModalFocusScope.Handle(KeyCode.Escape);
            yield return null;
            yield return null;
            ShowcaseSmoke.Check(handled && !dialog.gameObject.activeInHierarchy &&
                EventSystem.current.currentSelectedGameObject == prior, "Closing a modal restores the previous focus", checks);
            ShowcaseSmoke.Check(prior.GetComponentInChildren<UGUIFocusRing>() == outline && outline.isActiveAndEnabled,
                "Closing a modal returns the focus outline to the invoking button", checks);

            Press(home, "Switch to details");
            ShowcaseSmoke.Check(!home.gameObject.activeInHierarchy && !window.gameObject.activeInHierarchy &&
                details.gameObject.activeInHierarchy, "Switching pages hides the previous page-owned window", checks);
            Press(details, "Back to home");
            ShowcaseSmoke.Check(home.gameObject.activeInHierarchy, "Back restores the previous page", checks);
            Press(home, "Show waiting");
            yield return ShowcaseSmoke.Until(() => waiting.Find("Status").gameObject.activeInHierarchy, "Waiting delay");
            yield return ShowcaseSmoke.Until(() => !waiting.gameObject.activeInHierarchy, "Waiting dismissal");
            ShowcaseSmoke.Check(true, "Waiting appears and dismisses through the packaged overlay", checks);
            Press(home, "Show loading");
            yield return ShowcaseSmoke.Until(() => loading.GetComponentInChildren<Slider>().normalizedValue > 0, "Loading progress");
            yield return ShowcaseSmoke.Until(() => !loading.gameObject.activeInHierarchy, "Loading dismissal");
            ShowcaseSmoke.Check(true, "Loading reports progress and dismisses", checks);

            ShowcaseUguiNavigation.ReturnToStartup();
            yield return ShowcaseSmoke.Until(() => SceneManager.GetActiveScene().path == StartupShowcase.ScenePath,
                "Return to startup");
            ShowcaseSmoke.Check(FindFirstObjectByType<StartupShowcase>() && !FindFirstObjectByType<FrameworkShowcase>(),
                "UGUI sample returns to ClientStartup without creating a lobby", checks);
        }

        private static void Press(Transform root, string path) => root.Find(path).GetComponent<Button>().onClick.Invoke();
    }
}

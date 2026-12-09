using System;
using System.Collections;
using GGFramework.GGUI;
using GGFramework.GGUI.UGUI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GGFramework.GGUI
{
public sealed class UguiDemo : MonoBehaviour
{
    private static readonly Color Background = new Color32(22, 33, 51, 255);
    private static readonly Color Accent = new Color32(32, 105, 180, 255);
    private UISystem ui;
    private Font font;
    private Text status;
    private UGUIFocusRing focusRing;

    private void Start()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        ui = GGFramework.Demo.ShowcaseUi.Create(transform, "UGUI Root");

        // Build local prefab sources under an inactive root, then register their instances.
        var templates = new GameObject("Demo templates");
        templates.SetActive(false);
        templates.transform.SetParent(transform, false);
        RegisterPage(templates.transform, "Home", "GGUI · UGUI Demo", new[] {
            ("Open local window", (Action)(() => ui.ShowWindow("Inventory"))),
            ("Open dialog", (Action)OpenDialog),
            ("Switch to details", (Action)(() => ui.PresentPage("Details"))),
            ("Show loading", (Action)(() => StartCoroutine(ShowLoading()))),
            ("Show waiting", (Action)(() => StartCoroutine(ShowWaiting())))
        });
        RegisterPage(templates.transform, "Details", "Details", new[] {
            ("Back to home", (Action)(() => ui.DismissPage()))
        });
        RegisterWindow(templates.transform);
        ui.CreateFrameworkUIs(BuildDialog(templates.transform), BuildLoading(templates.transform), BuildWaiting(templates.transform));
        Destroy(templates);
        ui.PresentPage("Home");
    }

    private void LateUpdate()
    {
        var eventSystem = EventSystem.current;
        var selected = eventSystem ? eventSystem.currentSelectedGameObject : null;
        var button = selected && selected.transform.IsChildOf(transform)
            ? selected.GetComponent<Button>()
            : null;
        if (!button || !button.IsActive() || !button.IsInteractable())
        {
            if (focusRing) focusRing.gameObject.SetActive(false);
            return;
        }

        if (!focusRing)
        {
            var outline = Rect("Selection outline", button.transform, Vector2.zero, Vector2.one);
            focusRing = outline.gameObject.AddComponent<UGUIFocusRing>();
            focusRing.color = new Color32(255, 216, 90, 255);
            focusRing.WidthPixels = 3;
            focusRing.raycastTarget = false;
        }
        else if (focusRing.transform.parent != button.transform)
        {
            focusRing.transform.SetParent(button.transform, false);
        }
        focusRing.gameObject.SetActive(true);
    }

    private void RegisterPage(Transform parent, string name, string title, (string label, Action action)[] actions)
    {
        var source = Rect(name, parent, Vector2.zero, Vector2.one);
        source.gameObject.AddComponent<UIPage>();
        source.gameObject.AddComponent<Image>().color = Background;
        var view = ui.Create(UISystem.UILayer.Page, name, source.gameObject);
        ui.SetUIBase(UISystem.UILayer.Page, name, view);
        Label("Title", view.transform, title, 34, new Vector2(.12f, .80f), new Vector2(.88f, .96f));
        for (int i = 0; i < actions.Length; i++)
        {
            var item = actions[i];
            float y = .68f - i * .112f;
            Button(item.label, view.transform, item.label, new Vector2(.14f, y), new Vector2(.53f, y + .085f))
                .onClick.AddListener(() => item.action());
        }
        if (name == "Home")
            status = Label("Status", view.transform, "Try the local window, then switch pages.", 18,
                new Vector2(.14f, .04f), new Vector2(.91f, .18f));
    }

    private void RegisterWindow(Transform parent)
    {
        var source = Rect("Inventory", parent, new Vector2(.57f, .32f), new Vector2(.93f, .76f));
        source.gameObject.AddComponent<UIWindow>();
        source.gameObject.AddComponent<Image>().color = new Color32(45, 63, 88, 255);
        var view = ui.Create(UISystem.UILayer.Window, "Inventory", source.gameObject);
        ui.SetUIBase(UISystem.UILayer.Window, "Inventory", view);
        Label("Title", view.transform, "Page-owned window", 21, new Vector2(.05f, .50f), new Vector2(.95f, .92f));
        Button("Close window", view.transform, "Close", new Vector2(.18f, .13f), new Vector2(.82f, .38f))
            .onClick.AddListener(() => ui.HideWindow("Inventory"));
    }

    private UIDialog BuildDialog(Transform parent)
    {
        var root = Rect("UIDialog", parent, Vector2.zero, Vector2.one);
        var mask = Rect("Mask", root, Vector2.zero, Vector2.one);
        mask.gameObject.AddComponent<Image>().color = new Color32(0, 0, 0, 185);
        var content = Rect("Content", root, new Vector2(.24f, .24f), new Vector2(.76f, .76f));
        content.gameObject.AddComponent<Image>().color = Background;
        var title = Rect("ContainerTitle", content, new Vector2(.05f, .71f), new Vector2(.95f, .94f));
        Label("Label", title, "", 25, Vector2.zero, new Vector2(.82f, 1));
        Button("ButtonCancel", title, "×", new Vector2(.83f, 0), Vector2.one);
        var body = Rect("ContainerContent", content, new Vector2(.07f, .34f), new Vector2(.93f, .68f));
        Label("Label", body, "", 19, Vector2.zero, Vector2.one);
        var buttons = Rect("ContainerButtons", content, new Vector2(.12f, .08f), new Vector2(.88f, .29f));
        var layout = buttons.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.spacing = 12;
        var yes = Button("ButtonYes", buttons, "Yes", Vector2.zero, Vector2.zero);
        var no = Button("ButtonNo", buttons, "No", Vector2.zero, Vector2.zero);
        foreach (var button in new[] { yes, no })
        {
            ((RectTransform)button.transform).sizeDelta = new Vector2(120, 42);
            button.gameObject.AddComponent<LayoutElement>().preferredWidth = 120;
        }
        var dialog = root.gameObject.AddComponent<UIDialog>();
        dialog.yesButtonLabel = yes.transform.Find("Label").gameObject;
        dialog.noButtonLabel = no.transform.Find("Label").gameObject;
        return dialog;
    }

    private UILoading BuildLoading(Transform parent)
    {
        var root = Rect("UILoading", parent, Vector2.zero, Vector2.one);
        var content = Rect("LoadingContent", root, Vector2.zero, Vector2.one);
        content.gameObject.AddComponent<Image>().color = Background;
        var info = Label("Progress label", content, "Loading", 28, new Vector2(.2f, .52f), new Vector2(.8f, .68f));
        var bar = Rect("Progress", content, new Vector2(.24f, .43f), new Vector2(.76f, .47f));
        bar.gameObject.AddComponent<Image>().color = new Color32(55, 69, 90, 255);
        var fill = Rect("Fill", bar, Vector2.zero, Vector2.one);
        fill.gameObject.AddComponent<Image>().color = Accent;
        var slider = bar.gameObject.AddComponent<Slider>();
        slider.fillRect = fill;
        slider.interactable = false;
        var loading = root.gameObject.AddComponent<UILoading>();
        loading.baseLoadingRoot = content.gameObject;
        loading.labelInfo = info.gameObject;
        loading.pbLoading = bar.gameObject;
        return loading;
    }

    private UIWaiting BuildWaiting(Transform parent)
    {
        var root = Rect("UIWaiting", parent, Vector2.zero, Vector2.one);
        root.gameObject.AddComponent<Image>().color = new Color32(0, 0, 0, 185);
        var waiting = root.gameObject.AddComponent<UIWaiting>();
        waiting.view = Label("Status", root, "Waiting…", 28, new Vector2(.2f, .42f), new Vector2(.8f, .58f)).gameObject;
        waiting.delay = .15f;
        return waiting;
    }

    private void OpenDialog() => ui.PopDialog("Confirm action", "Try Tab, Escape, or a button.",
        (int)(UIDialog.Option.Yes | UIDialog.Option.No | UIDialog.Option.Cancel),
        option => status.text = "Dialog result: " + option);

    private IEnumerator ShowLoading()
    {
        var loading = ui.ShowLoading("UILoading", hint: "Simulated progress");
        float start = Time.unscaledTime;
        while (Time.unscaledTime - start < 1.5f)
        {
            float progress = Mathf.Clamp01((Time.unscaledTime - start) / 1.5f);
            loading.SetPercent(progress);
            loading.SetInfo($"Loading {progress:P0}");
            yield return null;
        }
        loading.SetPercent(1);
        ui.HideLoading();
        status.text = "Loading complete.";
    }

    private IEnumerator ShowWaiting()
    {
        ui.ShowWaiting(true);
        yield return new WaitForSecondsRealtime(1.2f);
        ui.ShowWaiting(false);
        status.text = "Waiting complete.";
    }

    private static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect;
    }

    private Text Label(string name, Transform parent, string value, int size, Vector2 min, Vector2 max)
    {
        var text = Rect(name, parent, min, max).gameObject.AddComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleCenter;
        text.raycastTarget = false;
        text.text = value;
        return text;
    }

    private Button Button(string name, Transform parent, string caption, Vector2 min, Vector2 max)
    {
        var rect = Rect(name, parent, min, max);
        var image = rect.gameObject.AddComponent<Image>();
        image.color = Accent;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        Label("Label", rect, caption, 19, Vector2.zero, Vector2.one);
        return button;
    }
}
}

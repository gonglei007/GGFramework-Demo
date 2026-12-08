using GGFramework.GGUI.UGUI;
using UnityEngine;
using UnityEngine.UI;
using PackagedUISystem = GGFramework.GGUI.UISystem;

namespace GGFramework.Demo
{
    internal static class ShowcaseUi
    {
        internal static PackagedUISystem Create(Transform owner, string rootName, bool tagRoot = true)
        {
            var root = new GameObject(rootName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            root.transform.SetParent(owner, false);
            if (tagRoot) root.tag = "UIRoot";
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(960, 540);

            var system = new GameObject("UGUI System");
            system.SetActive(false);
            system.transform.SetParent(root.transform, false);
            var ui = system.AddComponent<PackagedUISystem>();
            ui.Init(new UGUIImplementation(), root);
            system.SetActive(true);
            return ui;
        }
    }
}

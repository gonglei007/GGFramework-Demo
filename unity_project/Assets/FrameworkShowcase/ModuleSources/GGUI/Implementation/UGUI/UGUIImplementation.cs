using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

namespace GGFramework.GGUI.UGUI
{
    /// <summary>UGUI/TMP backend. Existing canvases and EventSystems are reused unchanged.</summary>
    public class UGUIImplementation : IUIImplementation, IUILayerOrdering, IDisposable
    {
        sealed class ClickBinding { public GameObject Target; public Button Button; public UGUIClickRelay Relay; public Action<GameObject> Handler; public UnityAction Wrapped; }
        readonly List<ClickBinding> clicks=new List<ClickBinding>();
        readonly Dictionary<GameObject, int> layers = new Dictionary<GameObject, int>();
        readonly Dictionary<Canvas, int> originalOrders = new Dictionary<Canvas, int>();
        readonly Dictionary<string, AnimationClip> animationClips = new Dictionary<string, AnimationClip>();
        public string Name=>"UGUI";
        public void Init(GameObject uiRoot,GameObject animationRoot)
        {
            if(!uiRoot)throw new ArgumentNullException(nameof(uiRoot));
            animationClips.Clear();
            if (animationRoot)
            {
                foreach (Animation template in animationRoot.GetComponentsInChildren<Animation>(true))
                    foreach (AnimationState state in template)
                        if (state.clip && state.clip.legacy) animationClips[state.name] = state.clip;
            }
            if(!uiRoot.GetComponentInParent<Canvas>(true))
            {
                var canvas=uiRoot.GetComponent<Canvas>()??uiRoot.AddComponent<Canvas>();
                canvas.renderMode=RenderMode.ScreenSpaceOverlay;
                if(!uiRoot.GetComponent<GraphicRaycaster>())uiRoot.AddComponent<GraphicRaycaster>();
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            if(!UnityEngine.Object.FindFirstObjectByType<EventSystem>())
                new GameObject("EventSystem",typeof(EventSystem),typeof(StandaloneInputModule));
#endif
        }
        public GameObject CreateLayerGroup(string layerName,int depth,Transform parent)
        {
            if(!parent)throw new ArgumentNullException(nameof(parent));
            var go=new GameObject(layerName,typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
            var rect=go.GetComponent<RectTransform>();rect.SetParent(parent,false);
            rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;
            var canvas=go.GetComponent<Canvas>();canvas.overrideSorting=true;canvas.sortingOrder=depth;
            RefreshLayerGroup(go, depth);
            return go;
        }

        public void RefreshLayerGroup(GameObject layerGroup, int logicalDepth)
        {
            if (!layerGroup.GetComponent<Canvas>()) layerGroup.AddComponent<Canvas>();
            if (!layerGroup.GetComponent<GraphicRaycaster>()) layerGroup.AddComponent<GraphicRaycaster>();
            layers[layerGroup] = logicalDepth;
            foreach (var dead in layers.Keys.Where(group => !group).ToArray()) layers.Remove(dead);
            foreach (var dead in originalOrders.Keys.Where(canvas => !canvas).ToArray()) originalOrders.Remove(dead);

            var parent = layerGroup.transform.parent;
            var rootCanvas = parent ? parent.GetComponentInParent<Canvas>(true) : null;
            int sortingLayer = rootCanvas ? rootCanvas.sortingLayerID : 0;
            var ordered = new List<Canvas>();
            foreach (var entry in layers.Where(pair => pair.Key.transform.parent == parent).OrderBy(pair => pair.Value)
                .ThenBy(pair => pair.Key.transform.GetSiblingIndex()))
            {
                var groupCanvas = entry.Key.GetComponent<Canvas>();
                ordered.Add(groupCanvas);
                var overrides = entry.Key.GetComponentsInChildren<Canvas>(true)
                    .Where(canvas => canvas != groupCanvas && canvas.overrideSorting).ToArray();
                foreach (var canvas in overrides)
                    if (!originalOrders.ContainsKey(canvas)) originalOrders[canvas] = canvas.sortingOrder;
                ordered.AddRange(overrides.OrderBy(canvas => originalOrders[canvas]));
            }
            int rootOrder = rootCanvas ? rootCanvas.sortingOrder : 0;
            if (rootOrder + ordered.Count > short.MaxValue)
                throw new InvalidOperationException("UGUI managed layers exceed the available Canvas sorting range.");
            for (int i = 0; i < ordered.Count; i++)
            {
                ordered[i].overrideSorting = true;
                ordered[i].sortingLayerID = sortingLayer;
                ordered[i].sortingOrder = rootOrder + i + 1;
            }
        }

        public IUITweener CreateTweener(GameObject target, string animName)
        {
            if (!target) return null;
            var animation = target.GetComponent<Animation>();
            if (!string.IsNullOrEmpty(animName) && (!animation || animation[animName] == null) &&
                animationClips.TryGetValue(animName, out var clip))
            {
                if (!animation)
                {
                    animation = target.AddComponent<Animation>();
                    animation.playAutomatically = false;
                }
                animation.AddClip(clip, animName);
            }
            return new UGUITweener(target, animName);
        }
        public GameObject FindGameObject(GameObject root,string path)
        {if(!root)return null;return string.IsNullOrEmpty(path)?root:root.transform.Find(path)?.gameObject;}
        public IUIText FindText(GameObject root,string path)=>WrapText(FindGameObject(root,path));
        public IUIButton FindButton(GameObject root,string path)
        {var button=FindGameObject(root,path)?.GetComponent<Button>();return button?new UGUIButton(button):null;}
        public IUIProgressBar FindProgressBar(GameObject root,string path)=>WrapProgressBar(FindGameObject(root,path));
        public IUILayoutGroup FindLayoutGroup(GameObject root,string path)
        {var go=FindGameObject(root,path);return go&&go.GetComponent<LayoutGroup>()?new UGUILayoutGroup(go):null;}
        public IUIText WrapText(GameObject go)
        {
            if(!go)return null;
            var tmp=go.GetComponent<TMP_Text>();if(tmp)return new UGUITMPText(tmp);
            var text=go.GetComponent<Text>();return text?new UGUIText(text):null;
        }
        public IUIProgressBar WrapProgressBar(GameObject go)
        {var slider=go?go.GetComponent<Slider>():null;return slider?new UGUIProgressBar(slider):null;}
        public void AddClickHandler(GameObject target,Action<GameObject> handler)
        {
            if(!target||handler==null)return;
            clicks.RemoveAll(b=>!b.Target);
            if(clicks.Any(b=>b.Target==target&&b.Handler==handler))return;
            var binding=new ClickBinding{Target=target,Handler=handler,Button=target.GetComponent<Button>()};
            if(binding.Button){binding.Wrapped=()=>handler(target);binding.Button.onClick.AddListener(binding.Wrapped);}
            else{binding.Relay=target.GetComponent<UGUIClickRelay>()??target.AddComponent<UGUIClickRelay>();binding.Relay.Add(handler);}
            clicks.Add(binding);
        }
        public void RemoveClickHandler(GameObject target,Action<GameObject> handler)
        {
            foreach(var binding in clicks.Where(b=>ReferenceEquals(b.Target,target)&&b.Handler==handler).ToArray())
            {Unbind(binding);clicks.Remove(binding);}
        }
        static void Unbind(ClickBinding binding)
        {if(binding.Button)binding.Button.onClick.RemoveListener(binding.Wrapped);if(binding.Relay)binding.Relay.Remove(binding.Handler);}
        public void Dispose(){foreach(var binding in clicks)Unbind(binding);clicks.Clear();layers.Clear();originalOrders.Clear();animationClips.Clear();}
    }
}

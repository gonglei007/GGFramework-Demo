using System.Collections.Generic;
using GGFramework.GGClient.Runtime;
using GGFramework.GGResource.Groups;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        // One cache for this lobby. Each lifetime owns a separate lease on the same badge.
        private const string ScopeGroup = "client-scopes";
        private const string BadgeKey = "badge";
        private readonly Dictionary<Scene, IResourceInfo> roomCards = new();
        private ClientScope pageScope;
        private IResourceInfo accountCard, pageCard;
        private int sessionNumber;

        internal IResourceInfo SharedBadge => localResourceGroups?.Inspect(ScopeGroup, ResourceTag.Other, BadgeKey);
        internal IResourceInfo VisiblePageCard => pageCard;
        private IResourceInfo ActiveRoomCard =>
            roomCards.TryGetValue(rooms.Current, out var card) ? card : null;
        private IResourceInfo CandidateCard
        {
            get
            {
                foreach (var pair in roomCards)
                    if (pair.Key != rooms.Current) return pair.Value;
                return null;
            }
        }

        private void InitializeScopeResources(IClientContext resources)
        {
            // Runtime-created artwork keeps this example independent of imported assets and bundles.
            var badge = new Texture2D(16, 16, TextureFormat.RGBA32, false)
                { name = "Shared lobby badge", filterMode = FilterMode.Point };
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    float d = Mathf.Abs(x - 7.5f) + Mathf.Abs(y - 7.5f);
                    badge.SetPixel(x, y, d > 7 ? Color.clear : d < 4
                        ? new Color(.1f, .32f, .42f) : new Color(.32f, .89f, .93f));
                }
            badge.Apply(false, true);
            localResourceGroups.RegisterAsset(ScopeGroup, ResourceTag.Other, "client", BadgeKey, badge);
            resources.Own(HoldCached(localResourceGroups, ScopeGroup, BadgeKey));
        }

        private IResourceInfo OwnCard(IClientContext owner, string key, string caption)
        {
            // Register the shared handle first so reverse cleanup releases the private card first.
            owner.Own(HoldCached(localResourceGroups, ScopeGroup, BadgeKey));
            var card = localResourceGroups.RegisterAsset(ScopeGroup, ResourceTag.Other, "client", key, new TextAsset(caption) { name = key });
            owner.Own(HoldCached(localResourceGroups, ScopeGroup, key));
            return card;
        }

        private void BindVisiblePage()
        {
            pageScope?.Dispose();
            pageCard = null;
            if (CurrentPage == null) return;
            pageScope = runtime.SessionContext.CreateChild("Page/" + CurrentPage.Name);
            pageScope.Defer("Cancel CsAsync page", CancelAsyncPage);
            pageCard = OwnCard(pageScope, "page", CurrentPage.Name == "Home" ? "主页" : "背包");
        }

        private void BindRoom(IClientContext stage, Scene room, string name)
        {
            // A candidate and the previous room coexist until ClientFlow commits or rolls back.
            roomCards.Add(room, OwnCard(stage, room.name, name));
            stage.Defer("Remove room card", () => roomCards.Remove(room));
        }

        private void DrawResourceScopes()
        {
            var badge = SharedBadge;
            var icon = localResourceGroups.FindAsset(ScopeGroup, ResourceTag.Other, BadgeKey) as Texture2D;
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(new GUIContent($"  全局共享徽标  × {badge.HoldCount}    每个作用域各持有一份", icon), textStyle);
            GUILayout.BeginHorizontal();
            DrawCard("账号", accountCard);
            DrawCard("页面", pageCard);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            DrawCard("场景", ActiveRoomCard);
            DrawCard("候选", CandidateCard);
            GUILayout.EndHorizontal();
            GUILayout.Label("卡片数字是专属引用数。切场准备时新旧并存，失败或取消只归还候选。", smallStyle);
            GUILayout.EndVertical();
        }

        private void DrawCard(string label, IResourceInfo card)
        {
            var caption = card?.Asset as TextAsset;
            GUILayout.Label($"{label}    {(caption ? caption.text : "—")}    × {card?.HoldCount ?? 0}",
                textStyle, GUILayout.ExpandWidth(true));
        }
    }
}

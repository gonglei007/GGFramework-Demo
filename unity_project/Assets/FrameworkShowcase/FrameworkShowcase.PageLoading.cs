using System.Collections;
using GGFramework.Core;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private readonly GenerationScope pageGeneration = new GenerationScope();
        public bool PageLoadBusy { get; private set; }
        public int PageResultsApplied { get; private set; }
        public int PageResultsIgnored { get; private set; }
        public string PageLoadedContent { get; private set; } = "尚未加载页面资料";

        public void RunPageLoadRace()
        {
            if (PageLoadBusy || CurrentPage == null) return;
            PageLoadBusy = true;
            StartCoroutine(LoadAcrossPageSwitch());
        }

        private IEnumerator LoadAcrossPageSwitch()
        {
            string previousPage = CurrentPage.Name;
            GenerationToken oldToken = pageGeneration.Capture();
            var session = runtime.SessionContext.Token;
            var oldLoad = StartPageLoad(previousPage);
            PageLoadedContent = $"正在加载 {previousPage} 的资料…";
            yield return null;

            if (!session.IsCurrent)
            {
                PageLoadBusy = false;
                yield break;
            }
            if (previousPage == "Home") OpenInventory();
            else Back();
            string nextPage = CurrentPage.Name;
            GenerationToken newToken = pageGeneration.Capture();
            var newLoad = StartPageLoad(nextPage);
            yield return newLoad;
            ApplyPageLoad(nextPage, newToken, newLoad.asset as TextAsset);

            // Hold delivery of the old request until the new page has applied its result.
            // This makes the race reproducible regardless of disk speed.
            yield return oldLoad;
            ApplyPageLoad(previousPage, oldToken, oldLoad.asset as TextAsset);
            PageLoadBusy = false;
        }

        private static ResourceRequest StartPageLoad(string page) =>
            Resources.LoadAsync<TextAsset>("FrameworkShowcase/Navigation" + page);

        private void ApplyPageLoad(string page, GenerationToken token, TextAsset result)
        {
            // Both page transitions and result application run on the Unity main thread.
            if (!token.IsCurrent)
            {
                PageResultsIgnored++;
                Log($"忽略 {page} 的迟到加载回调，当前页是 {CurrentPage.Name}。");
                return;
            }
            if (result == null)
            {
                PageLoadedContent = $"{page} 的资料加载失败。";
                Log(PageLoadedContent);
                return;
            }
            PageLoadedContent = result.text.Trim();
            PageResultsApplied++;
            Log($"已更新 {page} 的资料。");
        }

        private void HandlePageChanged(GGFramework.GGUI.UIPage previous)
        {
            if (ReferenceEquals(previous, CurrentPage)) return;
            BindVisiblePage();
            pageGeneration.Advance();
            var cached = StartupData?.Preload?.Borrow("Navigation" + CurrentPage?.Name);
            PageLoadedContent = cached ? cached.text.Trim() : "当前页尚未加载资料";
        }

        private void DrawPageLoadRace()
        {
            GUILayout.Space(18);
            Heading("Core · 切页与代次令牌", "先启动当前页加载，再切到另一页。新页显示自己的资料后，旧页的加载回调才交付。");
            Button("启动加载并切页", RunPageLoadRace, !PageLoadBusy);
            GUILayout.Label(PageLoadedContent, textStyle);
            GUILayout.Label($"已应用 {PageResultsApplied} 次    已忽略旧回调 {PageResultsIgnored} 次", smallStyle);
        }
    }
}

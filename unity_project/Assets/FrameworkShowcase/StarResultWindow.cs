using UnityEngine;
using static GGFramework.Demo.SkyportUI;

namespace GGFramework.Demo
{
    // GGUI owns visibility and page membership. Paint in the harbor's scaled IMGUI pass.
    public sealed class StarResultWindow : GGFramework.GGUI.UIWindow
    {
        internal const string Key = "Star result";
        internal enum Choice { None, Map, Next, Retry, Home }
        private string title, summary, record, caption;
        private bool won, next;

        internal void Bind(StarRound round, int best, bool saved, bool hasNext)
        {
            won = round.Won;
            next = won && saved && hasNext;
            title = round.Level.Title + "    /    " + (won ? "航线完成" : "时间已到");
            summary = $"命中  {round.Hits} / {round.Level.Goal}       偏离  {round.Misses}       得分  {round.Score}";
            record = best > 0 ? $"最高分    {best}" : "本关尚未通过";
            caption = !won ? "瞄准圆心，减少偏离，再试一次" : !saved ? "保存失败，请检查存档后重试" :
                hasNext ? "进度已保存，下一段航线已解锁" : "全部航线完成，进度已保存";
        }

        internal Choice Draw(SkyportUI sky)
        {
            if (!IsShowing()) return Choice.Home;
            float x = sky.W / 2 - 260, y = sky.H / 2 - 213;
            Box(new Rect(x, y, 520, 426), Ink, 24);
            Compass(new Vector2(x+260, y+54), 26, won ? Gold : Mist);
            sky.Text(new Rect(x, y+88, 520, 48), title, 30, Paper, true, true);
            sky.Text(new Rect(x, y+145, 520, 34), summary, 20, Mint, true);
            sky.Text(new Rect(x, y+190, 520, 38), record, 23, Gold, true, true);
            sky.Text(new Rect(x, y+233, 520, 30), caption, 18, Paper, true);
            if (sky.Action(new Rect(x+40, y+282, 440, 56), next ? "下一关" : "再试一次", true))
                return next ? Choice.Next : Choice.Retry;
            if (next && sky.Action(new Rect(x+40, y+350, 140, 48), "再试一次")) return Choice.Retry;
            if (Escape() || sky.Action(new Rect(x+(next ? 190 : 40), y+350, next ? 140 : 215, 48), "选择关卡"))
                return Choice.Map;
            if (sky.Action(new Rect(x+(next ? 340 : 265), y+350, next ? 140 : 215, 48), "返回大厅"))
                return Choice.Home;
            return Choice.None;
        }
    }
}

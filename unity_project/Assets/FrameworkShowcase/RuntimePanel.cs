#if !GG_DEMO_NO_DIAGNOSTICS
using UnityEngine;
using static GGFramework.Demo.SkyportUI;

namespace GGFramework.Demo
{
    // Value copy only. Even a frozen sample must not keep a resource, scene, callback or session alive.
    internal struct RuntimeSnapshot
    {
        internal bool Startup, Switching, Busy, RetryAvailable, Dialog;
        internal string Phase, State, Entry, Scene, Route, Socket, Pages, Top, WindowOwner, StarOwner;
        internal int Started, Total, Session, Badge, Account, Page, Room, Candidate, ActiveAssets,
            PendingAssets, Preloaded, Local, Shop, Effects, LobbyShared, LobbyExclusive, RoomShared,
            HttpId, HttpStatus, BusinessCode, ManualRetries, ProfileRetries, OnlineRetries,
            SocketRetries, RetryLimit, UpdateRetries, StarAssets;
    }

    // One instance per host. No static registry, polling coroutine, event binding or history.
    internal sealed partial class RuntimePanel
    {
        internal bool Open { get; private set; }
        internal bool Frozen { get; private set; }
        internal RuntimeSnapshot Sample { get; private set; }
        private Vector2 scroll;
        private double next;
        private int frame;

        internal void Show()
        {
            Open = true;
            Frozen = false;
            next = 0;
            scroll = Vector2.zero;
        }

        internal void Close()
        {
            Open = Frozen = false;
            Sample = default;
            ClearFaults();
        }

        internal void ToggleFreeze()
        {
            Frozen = !Frozen;
            next = 0;
        }

        internal bool Due(double now) => Open && !Frozen && now >= next;

        internal void Publish(RuntimeSnapshot sample, double now)
        {
            if (!Due(now)) return;
            Sample = sample;
            frame = Time.frameCount;
            next = now + .25;
        }

        internal void HandleShortcut()
        {
            var e = Event.current;
            if (e.type != EventType.KeyDown || e.keyCode != KeyCode.F3) return;
            e.Use();
            if (Open) Close(); else Show();
        }

        partial void ClearFaults();

        internal void Draw(SkyportUI ui, FrameworkShowcase lobby = null)
        {
            var s = Sample;
            float w = ui.W, h = ui.H;
            ui.Text(new Rect(32, 15, 270, 44), "运行诊断", 28, Gold, false, true);
            ui.Text(new Rect(33, 58, w-64, 27),
                $"{(Frozen ? "快照已冻结" : "实时  ·  250 ms")}     /     帧 {frame}     /     快照只读     /     F3 开关", 15, Mist);
            if (ui.Action(new Rect(w-311, 18, 130, 42), Frozen ? "恢复刷新" : "冻结快照", Frozen, 16))
                ToggleFreeze();
            if (ui.Action(new Rect(w-166, 18, 132, 42), "关闭  ×", false, 16) || Escape())
            {
                Close();
                return;
            }

            bool single = w < 1060;
            const float gap = 14, height = 276;
            float width = single ? w - 80 : (w - 80 - gap) / 2;
            float header = 96;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (lobby) header = DrawFaults(ui, lobby);
#endif
            var viewport = new Rect(32, header, w - 56, h - header - 19);
            scroll = GUI.BeginScrollView(viewport, scroll,
                new Rect(0, 0, w - 80, (height + gap) * (single ? 4 : 2) - gap));

            float x = 0, y = 0;
            int row = 0;
            void Card(int index, string title)
            {
                x = single ? 0 : index % 2 * (width + gap);
                y = (single ? index : index / 2) * (height + gap);
                row = 0;
                Box(new Rect(x, y, width, height), new Color32(17, 45, 61, 255), 8);
                Box(new Rect(x, y+16, 4, 22), Mint);
                ui.Text(new Rect(x+20, y+8, width-40, 38), title, 19, Gold, false, true);
                Box(new Rect(x+20, y+49, width-40, 1), Alpha(Mist, .22f));
            }
            void Row(string label, string value, bool accent = false)
            {
                float top = y + 56 + row++ * 30;
                ui.Text(new Rect(x+20, top, 161, 29), label, 15, Mist);
                ui.Text(new Rect(x+184, top, width-198, 29), value ?? "—", 16, accent ? Mint : Paper, false, accent);
            }

            Card(0, "01    客户端阶段   /   GGClient");
            Row("运行状态", s.State, true);
            Row("当前阶段", s.Phase);
            Row(s.Startup ? "启动步骤" : "就绪模块", $"{s.Started} / {s.Total}");
            Row("入口", s.Entry);
            Row("本地会话序号", s.Session == 0 ? "—" : s.Session.ToString());
            Row("练习场景", s.Scene);
            Row("场景切换", s.Switching ? "准备候选中" : "无", s.Switching);

            Card(1, "02    资源持有   /   GGResource");
            Row("client-scopes", $"全局共享徽标 × {s.Badge}", true);
            Row("专属卡片", $"账号 {s.Account}   页面 {s.Page}   场景 {s.Room}   候选 {s.Candidate}");
            Row("practice-assets", $"场景 {s.ActiveAssets}     候选 {s.PendingAssets}");
            Row("lobby-preload", $"{(s.Startup ? "启动预载" : "启动交接")} {s.Preloaded}");
            Row("showcase", $"本地配置 {s.Local}");
            Row("lobby  /  room", $"大厅共享 {s.LobbyShared}   独占 {s.LobbyExclusive}   房间共享 {s.RoomShared}");
            Row("config-shop  /  VFX", $"商店图标 {s.Shop}     特效租约 {s.Effects}");

            Card(2, "03    请求与重试   /   GGNetwork");
            Row("回环 HTTP", s.HttpId == 0 ? "未请求" : $"#{s.HttpId}   {s.Route}", true);
            Row("状态码 / 业务码", s.Busy ? "请求中" : s.HttpId == 0 ? "—" : $"{s.HttpStatus} / {s.BusinessCode}");
            Row("手动重试", $"{s.ManualRetries} 次" + (s.RetryAvailable ? "   等待确认" : ""));
            Row("资料 / 联机重试", $"{s.ProfileRetries} / {s.OnlineRetries} 次    各限 {s.RetryLimit} 次");
            Row("WebSocket", s.Socket);
            Row("独立连接重试", $"{s.SocketRetries} 次");
            Row("启动更新重试", s.UpdateRetries < 0 ? "—" : $"{s.UpdateRetries} 次");

            Card(3, "04    页面栈   /   GGUI");
            Row("栈底 → 栈顶", s.Pages ?? "未创建", true);
            Row("当前页面", s.Top);
            Row("Details 窗口归属", s.WindowOwner ?? "未显示");
            Row("HTTP 提示", s.Dialog ? "等待处理" : "无");
            Row("页面资源持有", $"专属卡片 × {s.Page}");
            Row("页面持有者", s.Page > 0 ? "Page/" + s.Top : "—");
            Row("星轨结算 / 目标", $"{s.StarOwner ?? "未显示"} / 持有 × {s.StarAssets}");
            GUI.EndScrollView();
        }
    }
}
#endif

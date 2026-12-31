using GGFramework.GGClient.Startup;
using UnityEngine;
using static GGFramework.Demo.SkyportUI;

namespace GGFramework.Demo
{
    public sealed partial class StartupShowcase
    {
        private SkyportUI sky;
        private bool tools, online;

        private void DrawDeparture()
        {
            var ui = sky;
            float w = ui.W, h = ui.H;
            ui.Brand();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (tools)
            {
                float panel = Mathf.Min(w, 660);
                Box(new Rect(w - panel, 0, panel, h), Alpha(Ink, .97f));
#if !GG_DEMO_NO_DIAGNOSTICS
                if (ui.Action(new Rect(w - 317, 25, 136, 46), "运行诊断")) diagnostics.Show();
#endif
                ui.Text(new Rect(w - panel + 32, 21, 240, 54), "启动调试", 26, Gold, false, true);
                if (ui.Action(new Rect(w - 165, 25, 138, 46), "返回启程  ×") || Escape())
                {
                    tools = false;
                    return;
                }
                var button = GUI.skin.button;
                var label = GUI.skin.label;
                try
                {
                    GUI.skin.button = ui.Button;
                    GUI.skin.label = new GUIStyle(label) { font = ui.Button.font, fontSize = 16, wordWrap = true };
                    DrawStartupTools(new Rect(w - panel + 28, 85, panel - 56, h - 110));
                }
                finally { GUI.skin.button = button; GUI.skin.label = label; }
                return;
            }
#endif

            bool running = flow?.Current.State == StartupState.Running || entering;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (ui.Action(new Rect(w - 195, 28, 157, 46), "开发者工具"))
            {
                tools = true;
                return;
            }
#else
#if !GG_DEMO_NO_DIAGNOSTICS
            if (ui.Action(new Rect(w - 195, 28, 157, 46), "运行诊断")) diagnostics.Show();
#endif
#endif
            float x = ui.Tall ? (w - 400) / 2 : Mathf.Max(56, w * .065f);
            float y = ui.Tall ? h - 474 : h * .5f - 183;
            if (ui.Tall) Box(new Rect(0, y - 22, w, h - y + 22), Alpha(Ink, .83f));
            ui.Text(new Rect(x+2, y, 405, 30), "S K Y B O U N D    /    0 1", 16, Gold, false, true);
            Line(new Vector2(x+241, y+16), new Vector2(x+387, y+16), Alpha(Gold, .64f));
            Compass(new Vector2(x+392,y+16), 7, Gold);
            ui.Text(new Rect(x-3, y+38, 450, 118), "云海航线", 95, Alpha(Ink, .6f), false, true);
            ui.Text(new Rect(x-5, y+34, 450, 118), "云海航线", 95, Paper, false, true);
            ui.Text(new Rect(x+3, y+158, 430, 36), "从晴空港出发，点亮云海中的航标。", 19, Paper);

            if (flow == null)
            {
                ui.Text(new Rect(x,y+235,405,45), "启动配置异常，请打开运行诊断查看。", 18, Gold);
                return;
            }
            if (running)
            {
                var step = flow.Current;
                string text = entering ? "正在进入晴空港" : current?.Batch != null ? "正在准备大厅资源" :
                    current?.Authenticating == true ? "正在连接游戏服" : "正在检查资源更新";
                float fraction = entering ? 1 : (step.CompletedStages + (current?.Batch?.Progress ??
                    current?.Update?.Fraction ?? 0)) / Mathf.Max(1f, step.TotalStages);
                ui.Text(new Rect(x,y+223,400,42), $"{text}    {fraction:P0}", 19, Paper);
                Box(new Rect(x,y+272,400,5), Alpha(Paper, .25f));
                Box(new Rect(x,y+272,400 * Mathf.Clamp01(fraction),5), Gold);
                if (!entering && (ui.Action(new Rect(x,y+302,400,54), "取消启动") || Escape()))
                {
                    CancelCurrent();
                    status = "Cancelled";
                }
                return;
            }

            bool failed = flow.Current.State == StartupState.Failed;
            if (failed) ui.Text(new Rect(x,y+195,430,34), "启动失败，可重新启程或打开诊断查看详情。", 16, Gold);
            for (int i = 0; i < 2; i++)
            {
                bool pick = online == (i == 1);
                var r = new Rect(x+i*204, y+232, 196, 50);
                bool hover = r.Contains(Event.current.mousePosition);
                Box(r, Alpha(Ink, hover ? .82f : .53f), 4);
                if (pick) Box(new Rect(r.x, r.yMax-3, r.width, 3), Gold);
                ui.Text(r, i == 0 ? "离线探索" : "联机探索", 19, pick ? Gold : Paper, true, pick);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) online = i == 1;
            }
            bool launch = ui.Action(new Rect(x, y+299, 400, 68), failed ? "重新启程" : "启    程", true, 25);
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return)
            {
                launch = true;
                Event.current.Use();
            }
            ui.Text(new Rect(x+2,y+380,430,28), settings.UpdateEndpoint != null ? "更新环境  /  " + settings.Environment :
                online ? "本机模拟登录  ·  无需真实账号" : "本机资源更新  ·  无需登录", 16, Mist);
            if (launch) Present(online ? Mode.Online : Mode.Normal);
        }
    }
}

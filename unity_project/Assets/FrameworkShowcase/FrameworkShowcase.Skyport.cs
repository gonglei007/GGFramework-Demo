using UnityEngine;
using static GGFramework.Demo.SkyportUI;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private SkyportUI sky;
        private GUIStyle activeTab;
        private bool directory, compactLog;
        private int lights;
        private bool claimed;
        private float litAt;
        private static readonly string[] stops = { "灯塔", "观星台", "飞艇" };
        private static readonly string[] dock = { "配置商店", "渲染特效", "角色背包", "场景切换", "UI 体验", "全部模块" };

        internal bool LightBeacon(int index)
        {
            if (selected != 0 || directory || packOpen || index != lights || lights >= stops.Length) return false;
            Log($"航标 {index + 1} · {stops[index]} 已点亮");
            lights++;
            litAt = Time.unscaledTime;
            return true;
        }

        internal bool ClaimFlight()
        {
            if (selected != 0 || directory || packOpen || claimed || lights != stops.Length || !subscribed) return false;
            claimed = true;
            PublishCoin();
            return true;
        }

        private void DrawHarbor()
        {
            float w = sky.W, h = sky.H;
            if (directory)
            {
                DrawDirectory();
                return;
            }
            sky.Brand();
            float x = w * .055f;
            float y = sky.Tall ? h - 427 : h * .32f;
            if (sky.Tall) Box(new Rect(0, y-12, w, h-y+12), Alpha(Ink, .85f));
            if (sky.Action(new Rect(w-181, 28, 146, 46), "返回启动页"))
            {
                ShowcaseUguiNavigation.ReturnToStartup();
                return;
            }
            if (sky.Action(new Rect(w-334, 28, 138, 46), $"金币    {Coins}"))
            {
                SelectShowcaseTab(1);
                return;
            }
            string connection = StartupData == null ? "独立入口" : StartupSession == null ? "离线探索" : "联机探索";
            sky.Text(new Rect(x, y, 360, 27), $"{connection}   /   {StartupData?.Version ?? "LOCAL"}", 17, Gold, false, true);
            sky.Text(new Rect(x-4, y+23, 346, 94), "晴空港", 72, Paper, false, true);
            Line(new Vector2(x,y+127), new Vector2(x+265,y+127), Alpha(Gold,.7f));
            sky.Text(new Rect(x, y+143, 355, 40), $"航标巡游     {lights} / 3", 23, Paper, false, true);
            if (lights < 3 || claimed)
                sky.Text(new Rect(x, y+184, 365, 34), claimed ? "巡游完成，金币已到账" :
                    $"点击发光的航标 · {stops[lights]}", 18, Paper);
            else if (sky.Action(new Rect(x, y+181, 273, 42),
                subscribed ? "领取  1  金币" : "打开 Core 恢复金币订阅"))
            {
                if (!subscribed) SelectShowcaseTab(1);
                else ClaimFlight();
                return;
            }
            if (sky.Action(new Rect(x, y+232, 273, 54), "星轨挑战", true))
            {
                OpenStarMap();
                return;
            }
            DrawBeacons();
            DrawDock();
        }

        private void DrawBeacons()
        {
            Vector2 previous = default;
            for (int i = 0; i < stops.Length; ++i)
            {
                Vector2 p = i == 0 ? sky.Point(.34f,.43f) : i == 1 ? sky.Point(.535f,.295f) : sky.Point(.80f,.17f);
                if (sky.Tall)
                    p = new Vector2((.18f + i * .31f) * sky.W, 121 + (sky.H - 615) * (.88f - i * .40f));
                else
                {
                    // A 4:3 crop moves the lighthouse under the quest panel.
                    float minimum = i == 0 ? sky.W * .055f + 336 : previous.x + 115;
                    p.x = Mathf.Clamp(p.x, minimum, sky.W - 65);
                }
                p.y = Mathf.Max(124, p.y);
                if (i > 0)
                {
                    int ticks = Mathf.Max(4, (int)(Vector2.Distance(previous, p) / 15));
                    for (int j = 2; j < ticks - 1; j++)
                    {
                        var dot = Vector2.Lerp(previous, p, (float)j / ticks);
                        Box(new Rect(dot.x-3, dot.y-3, 6, 6), Alpha(Ink,.7f), 3);
                        Box(new Rect(dot.x-2, dot.y-2, 4, 4), i <= lights ? Gold : Mist, 2);
                    }
                }
                previous = p;
                bool active = lights == i;
                bool lit = lights > i;
                var tint = active ? Gold : lit ? Mint : Mist;
                var hit = new Rect(p.x-34,p.y-34,68,68);
                float pulse = Mathf.PingPong(Time.unscaledTime * 1.35f, 1);
                float r = active ? (hit.Contains(Event.current.mousePosition) ? 31 : 26) : 19;
                if (active || lit && i == lights-1 && Time.unscaledTime-litAt < .48f)
                {
                    float wave = active ? 35 + 7 * pulse : 28 + 97 * (Time.unscaledTime-litAt);
                    GUI.DrawTexture(new Rect(p.x-wave,p.y-wave,2*wave,2*wave), Texture2D.whiteTexture,
                        ScaleMode.StretchToFill,true,0,tint,2,wave);
                }
                Box(new Rect(p.x-r,p.y-r,r*2,r*2), tint, r);
                Box(new Rect(p.x-r+2,p.y-r+2,r*2-4,r*2-4), Ink, r-2);
                if (lit) Compass(p, 10, Mint);
                else sky.Text(hit, (i+1).ToString(), active ? 23 : 17, tint, true, true);
                if (active)
                {
                    var label = new Rect(p.x-57,p.y+44,114,37);
                    Box(label, Alpha(Ink,.93f), 5);
                    sky.Text(label, stops[i], 18, Gold, true);
                    if (GUI.Button(hit, GUIContent.none, GUIStyle.none) ||
                        GUI.Button(label, GUIContent.none, GUIStyle.none))
                    {
                        LightBeacon(i);
                        return;
                    }
                }
            }
        }

        private void DrawDock()
        {
            float width = Mathf.Min(1000, sky.W-50), step = width / dock.Length;
            float left = (sky.W-width)/2, top = sky.H-126;
            Box(new Rect(left, top, width, 102), Alpha(Ink,.93f), 9);
            Line(new Vector2(left+12,top),new Vector2(left+width-12,top),Gold);
            for (int i = 0; i < dock.Length; ++i)
            {
                var r = new Rect(left+step*i, top, step, 102);
                if (i != 0) Box(new Rect(r.x,top+18,1,66), Alpha(Gold,.32f));
                bool hover = r.Contains(Event.current.mousePosition);
                if (hover) Box(r, Alpha(Gold, .13f), 8);
                var p = new Vector2(r.center.x,top+(hover ? 32 : 36));
                DockIcon(p, i, hover ? Paper : Gold);
                sky.Text(new Rect(r.x,top+56,step,34),dock[i],18,Paper,true);
                if (!GUI.Button(r, GUIContent.none, GUIStyle.none)) continue;
                switch (i)
                {
                    case 0: OpenDestination(ShopTab); break;
                    case 1: OpenDestination(EffectsTab); break;
                    case 2: EnterPack(); break;
                    case 3: OpenDestination(JourneyTab); break;
                    case 4: ShowcaseUguiNavigation.Open(); break;
                    default: directory = true; break;
                }
                return;
            }
        }

        private static void DockIcon(Vector2 p, int index, Color color)
        {
            void Stroke(float x, float y, float u, float v) =>
                Line(p + new Vector2(x,y),p + new Vector2(u,v),color,2.3f);
            switch (index)
            {
                case 0:
                    Stroke(-14,-7,14,-7); Stroke(-14,-7,-12,12); Stroke(14,-7,12,12); Stroke(-12,12,12,12);
                    Stroke(-6,-3,-6,-12); Stroke(6,-3,6,-12); Stroke(-6,-12,6,-12);
                    break;
                case 1:
                    Compass(p,12,color);
                    break;
                case 2:
                    Stroke(-11,-9,11,-9); Stroke(-11,-9,-13,13); Stroke(11,-9,13,13); Stroke(-13,13,13,13);
                    Stroke(-5,-9,-5,-14); Stroke(-5,-14,5,-14); Stroke(5,-14,5,-9);
                    Stroke(-11,-1,11,-1); Stroke(0,-4,0,4);
                    break;
                case 3:
                    Stroke(-17,10,-4,-12); Stroke(-4,-12,10,10); Stroke(4,0,10,-7); Stroke(10,-7,19,10);
                    Stroke(-17,10,19,10); Stroke(-9,-3,-4,0); Stroke(-4,0,1,-3);
                    break;
                case 4:
                    Stroke(-16,-11,16,-11); Stroke(-16,11,16,11); Stroke(-16,-11,-16,11); Stroke(16,-11,16,11);
                    Stroke(-16,-4,16,-4); Stroke(-6,-4,-6,11);
                    break;
                default:
                    for (int i = 0; i < 4; i++) Box(new Rect(p.x-13+i%2*16,p.y-13+i/2*16,10,10),color,2);
                    break;
            }
        }

        private static readonly string[] hints =
        {
            "", "查看金币事件与对象复用", "加载资源，观察引用变化", "从请求到断线重连",
            "打开背包，返回时关闭弹窗", "模拟登录和支付", "修改脚本，计算奖励",
            "设置并发上限和加载次序", "播放音乐，尝试存档冲突", "体验冲击波与镜头震动",
            "进入训练场，模拟切场失败", "切换货架，观察图标加载", "恢复会话并补拉数据",
            "串行启动与切页取消", "查看内存和显存占用", "观察任务排队与超时"
        };

        private void DrawDirectory()
        {
            float w = sky.W, h = sky.H;
            Box(new Rect(0,0,w,h), Alpha(Ink,.91f));
            if (sky.Action(new Rect(w-191, 31, 152, 48), "返回空港  ×") || Escape())
            {
                directory = false;
                return;
            }
#if !GG_DEMO_NO_DIAGNOSTICS
            if (sky.Action(new Rect(w-356, 31, 150, 48), "运行诊断")) Diagnostics.Show();
#endif
            sky.Text(new Rect(45,25,210,60), "全部模块", 32, Gold, false, true);
            sky.Text(new Rect(46,89,w-90,28), $"GGFramework   /   Unity {Application.unityVersion}   /   {runtime.State}",16,Mist);
            if (StartupData?.Preload is { IsDisposed: false } preload)
                sky.Text(new Rect(46,117,w-80,30), preload.Summary, 15, Mist);
            int columns = sky.Tall ? 2 : 3;
            float cell = (w-84)/columns, row = Mathf.Min(139, (h-174) / (sky.Tall ? 8 : 5));
            int slot = 0;
            for (int i = 1; i < tabs.Length; i++)
            {
                if (i == AsyncTab && Orchestration.AsyncDemo.Provider == null) continue;
                var r = new Rect(45 + slot%columns*cell, 159 + slot/columns*row, cell-13, row-12);
                bool hover = r.Contains(Event.current.mousePosition);
                Box(r, hover ? new Color32(43,88,101,246) : new Color32(21,51,69,240), 6);
                Box(new Rect(r.x,r.y+10,3,r.height-20), hover ? Gold : Alpha(Mist,.28f));
                sky.Text(new Rect(r.x+15,r.y,44,r.height),i.ToString("00"),17,Gold);
                bool detail = r.height >= 68;
                sky.Text(new Rect(r.x+60,r.center.y-(detail ? 30 : 16),r.width-64,32),tabs[i],19,Paper,false,true);
                if (detail) sky.Text(new Rect(r.x+60,r.center.y+2,r.width-64,25),hints[i],15,Mist);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none))
                {
                    directory = false;
                    SelectShowcaseTab(i);
                    return;
                }
                slot++;
            }
        }
    }
}

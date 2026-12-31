using System;
using static GGFramework.Demo.SkyportUI;
using GGFramework.Core;
using UnityEngine;
using GGFramework.GGUser.Channels;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private readonly string[] tabs = { "开始体验", "Core 基础", "资源管理", "HTTP 网络", "UI 导航", "用户 / SDK", "Lua 脚本", "资源预算 / 队列", "音频 / 存档", "渲染 / 特效", "客户端运行期", "配置 / 商店", "联机恢复", "CsAsync 编排", "内存监控 / 压测", "异步任务监控" };
        private int selected;
        private Vector2 contentScroll;
        private Vector2 logScroll;
        private GUIStyle headingStyle, textStyle, buttonStyle, smallStyle;
        private Font font;
        private SkyportUI.Backdrops backdrops;
        private string luaSource = "local coins = 128\nreturn 'Lua reward: ' .. (coins * 2)";
        public string LuaResult { get; private set; } = "尚未执行";

        private void PrepareStyles()
        {
            if (sky != null) return;
            sky = new SkyportUI(backdrops);
            font = sky.Button.font;
            headingStyle = new GUIStyle(GUI.skin.label) { font = font, fontSize = 21, fontStyle = FontStyle.Bold, wordWrap = true };
            textStyle = new GUIStyle(GUI.skin.label) { font = font, fontSize = 16, wordWrap = true, richText = false };
            smallStyle = new GUIStyle(textStyle) { fontSize = 13 };
            headingStyle.normal.textColor = Gold;
            smallStyle.normal.textColor = Mist;
            textStyle.normal.textColor = Paper;
            buttonStyle = sky.Button;
            activeTab = new GUIStyle(buttonStyle) { normal = buttonStyle.active };
        }

#if GG_DEMO_NO_DIAGNOSTICS
        private bool OverlayOpen => false;
#else
        private bool OverlayOpen => Diagnostics.Open;
#endif

        private void OnGUI()
        {
            if (!ready) return;
            PrepareStyles();
#if !GG_DEMO_NO_DIAGNOSTICS
            Diagnostics.HandleShortcut();
#endif
            sky.Begin(!OverlayOpen && (selected == 0 || immersive || packOpen), !packOpen && immersive && selected == JourneyTab && InTraining);
            try
            {
#if !GG_DEMO_NO_DIAGNOSTICS
                if (Diagnostics.Open)
                {
                    double now = Time.realtimeSinceStartupAsDouble;
                    if (Diagnostics.Due(now)) Diagnostics.Publish(CaptureDiagnostics(), now);
                    Diagnostics.Draw(sky, this);
                    return;
                }
#endif
                if (Flying) DrawFlight();
                else if (packOpen) DrawPack();
                else if (selected == 0) DrawHarbor();
                else if (immersive) DrawDestination();
                else DrawModule();
            }
            finally { sky.End(); }
        }

        private void DrawModule()
        {
            float width = sky.W, height = sky.H;
            if (sky.Action(new Rect(22, 17, 145, 45), "‹  返回空港") || Escape())
            {
                SelectShowcaseTab(0);
                return;
            }
            sky.Text(new Rect(182, 11, width - (HasDestination ? 494 : 362), 54), tabs[selected], sky.Tall ? 19 : 23, Paper, false, true);
            if (sky.Action(new Rect(width - 174, 17, 152, 45), "全部模块"))
            {
                SelectShowcaseTab(0);
                directory = true;
                return;
            }
            if (HasDestination && sky.Action(new Rect(width - 306, 17, 122, 45), "体验视图"))
            {
                OpenDestination(selected);
                return;
            }
            Line(new Vector2(20, 78), new Vector2(width-20, 78), Alpha(Gold, .5f));
            float left = sky.Tall ? 20 : 234;
            if (!sky.Tall)
            {
                Box(new Rect(18, 96, 195, height-116), new Color32(17, 45, 61, 255), 8);
                GUILayout.BeginArea(new Rect(26, 106, 179, height-137));
                tabScroll = GUILayout.BeginScrollView(tabScroll);
                for (int i = 0; i < tabs.Length; i++)
                {
                    if (i == AsyncTab && Orchestration.AsyncDemo.Provider == null) continue;
                    if (GUILayout.Button(i == 0 ? "空港大厅" : tabs[i], i == selected ? activeTab : buttonStyle))
                        SelectShowcaseTab(i);
                }
                GUILayout.EndScrollView();
                GUILayout.EndArea();
            }
            float logHeight = compactLog ? 53 : Mathf.Clamp(height * .24f, 146, 220);
            float logY = height - logHeight - 18;
            GUILayout.BeginArea(new Rect(left, 99, width-left-28, logY-110));
            contentScroll = GUILayout.BeginScrollView(contentScroll);
            try
            {
                switch (selected)
                {
                    case 1: DrawCore(); break;
                    case 2: DrawResources(); break;
                    case 3: DrawNetwork(); break;
                    case 4: DrawNavigation(); break;
                    case 5: DrawUser(); break;
                    case 6: DrawLua(); break;
                    case 7: DrawBudgetExperience(); break;
                    case 8: DrawOptionalCore(); break;
                    case 9: DrawHitEffects(); break;
                    case 10: DrawClientRuntime(); break;
                    case ShopTab: DrawConfigShop(); break;
                    case OnlineTab: DrawOnlineRecovery(); break;
                    case AsyncTab: DrawAsyncPanel(); break;
                    case MemoryTab: DrawMemory(); break;
                    case TasksTab: DrawTasks(); break;
                }
            }
            finally { GUILayout.EndScrollView(); GUILayout.EndArea(); }

            Box(new Rect(left, logY, width-left-20, logHeight), new Color32(15, 40, 55, 255), 6);
            sky.Text(new Rect(left+16, logY+5, 170, 42), $"操作记录   {messages.Count}", 17, Gold);
#if !GG_DEMO_NO_DIAGNOSTICS
            if (sky.Action(new Rect(width-365, logY+7, 119, 38), "运行诊断", false, 15)) Diagnostics.Show();
#endif
            if (sky.Action(new Rect(width-234, logY+7, 95, 38), "清空", false, 15)) messages.Clear();
            if (sky.Action(new Rect(width-127, logY+7, 95, 38), compactLog ? "展开" : "收起", false, 15))
                compactLog = !compactLog;
            if (compactLog) return;
            GUILayout.BeginArea(new Rect(left+14, logY+51, width-left-47, logHeight-60));
            logScroll = GUILayout.BeginScrollView(logScroll);
            foreach (string line in messages) GUILayout.Label(line, smallStyle);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private static void Fill(Rect area, Color color) => Box(area, color);

        private void Heading(string title, string explanation)
        {
            GUILayout.Label(title, headingStyle);
            GUILayout.Space(8);
            GUILayout.Label(explanation, textStyle);
            GUILayout.Space(14);
        }
        private void Button(string label, Action action, bool enabled = true)
        {
            bool previous = GUI.enabled;
            GUI.enabled = enabled;
            if (GUILayout.Button(label, buttonStyle))
            {
                try { action(); }
                catch (Exception e) { Log("操作失败: " + e.Message); }
            }
            GUI.enabled = previous;
        }
        private void DrawCore()
        {
            Heading("Core：事件、状态、对象复用与线程", "先在金币为 0 时进入 Running（守卫拒绝），发布金币事件后再进入；关闭订阅后发布，金币保持不变。");
            GUILayout.Label("金币：" + Coins + "    订阅：" + (subscribed ? "开启" : "关闭") + "    状态：" + Machine.Current, textStyle);
            GUILayout.BeginHorizontal();
            Button("发布金币 +1", PublishCoin);
            Button(subscribed ? "取消订阅" : "恢复订阅", () => SubscribeCoins(!subscribed));
            Button("进入 Running", () => ChangeFlow(Flow.Running));
            Button("回到 Idle", () => ChangeFlow(Flow.Idle));
            GUILayout.EndHorizontal();
            GUILayout.Space(12);
            GUILayout.Label("对象池：使用中 " + ActiveCount + " / 空闲 " + InactiveCount + "。归还后再次取出，比较记录中的 instanceID。", textStyle);
            GUILayout.BeginHorizontal();
            Button("取出对象", () => SpawnToken(), ActiveCount < 8);
            Button("归还对象", ReleaseToken, ActiveCount > 0);
            GUILayout.EndHorizontal();
            GUILayout.Space(12);
            GUILayout.BeginHorizontal();
            Button("后台计算 → 主线程回调", RunBackground, !backgroundBusy);
            Button("协程延迟完成", RunCoroutine, !coroutineBusy);
            GUILayout.EndHorizontal();
            GUILayout.Label("完成：后台 " + BackgroundCompletions + " / 协程 " + CoroutineCompletions, textStyle);
            GUILayout.Label("可写路径：" + PersistentPathResolver.Best + "\n格式化：" + FormatUtil.DataSize(1572864), smallStyle);
        }
        private void DrawResources()
        {
            Heading("资源：异步加载、缓存与引用计数", "加载一次引用为 1；再加载一次复用缓存、引用为 2；释放一次资源仍存在；再释放一次移除缓存。");
            GUILayout.Label(ResourceStatus + "\n当前引用：" + (CachedResource == null ? 0 : CachedResource.HoldCount), textStyle);
            GUILayout.BeginHorizontal();
            Button("加载 / 获取引用", () => LoadResource(), !ResourceBusy);
            Button("释放一个引用", ReleaseResource, LocalHolds > 0 && !ResourceBusy);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Button("加载缺失资源", () => LoadResource(true), !ResourceBusy);
#endif
            GUILayout.EndHorizontal();
            var text = BorrowConfig();
            if (text) GUILayout.Label(text.text, textStyle);
            GUILayout.Space(14);
            GUILayout.Label("界面只借用文本。每次加载持有一个句柄，归还最后一个句柄时销毁运行时副本。", smallStyle);
            GUILayout.Space(12);
            GUILayout.BeginHorizontal();
#if UNITY_EDITOR
            Button("Simulation 模拟加载", LoadSimulation, !bundleBusy);
#endif
            Button("加载真实 AssetBundle", LoadSampleBundle, !bundleBusy);
            GUILayout.EndHorizontal();
            GUILayout.Label(BundleResult, smallStyle);
            GUILayout.Space(12);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Button("验证热更切换与回退", RunHotUpdate, !HotUpdateBusy);
            GUILayout.Label(HotUpdateReport, smallStyle);
#endif
            DrawGroupExperience();
        }
        private void DrawNetwork()
        {
            DrawWebSocketExperience();
            DrawHttpDns();
            Heading("HTTP：本机服务与异常交互", "通过 GGNetwork 主线程驱动发送 UnityWebRequest。运行诊断可查看请求状态和重试次数。");
            GUILayout.Label(ServerAddress + "\n请求状态：" + (NetworkBusy ? "等待响应…" : "空闲") +
                $"    HTTP：{NetworkHttpStatus}    业务码：{NetworkCode}    503 请求：{UnavailableRequests}", textStyle);
            GUILayout.BeginHorizontal();
            bool enabled = server != null && !NetworkBusy && !HasNetworkDialog;
            Button("成功 200", () => SendRequest("success"), enabled);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Button("业务失败 409", () => SendRequest("business-error"), enabled);
            Button("服务不可用 503", () => SendRequest("unavailable"), enabled);
#endif
            GUILayout.EndHorizontal();
            Button("取消当前请求", CancelRequest, NetworkBusy);
            if (HasNetworkDialog)
            {
                GUILayout.Space(12);
                GUILayout.Label(dialogMessage, textStyle);
                GUILayout.BeginHorizontal();
                Button("重试", () => ResolveNetworkDialog(true), retryRoute != null);
                Button("取消 / 关闭", () => ResolveNetworkDialog(false));
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("服务仅监听 127.0.0.1 随机端口；退出播放时关闭。WebGL 不支持本机 TCP fixture。", smallStyle);
        }
        private void DrawNavigation()
        {
            Heading("UI：页面栈与页面所属窗口", "大厅使用 GGUI UGUI 包的独立页面栈。进入背包、打开详情后返回主页，背包及其窗口应同时隐藏。重复进入、返回不应累积页面。");
            GUILayout.BeginHorizontal();
            Button("进入背包", OpenInventory, !PageLoadBusy);
            Button("打开详情窗口", ShowDetails);
            Button("关闭所有窗口", HideDetails);
            Button("返回主页", Back, !PageLoadBusy);
            GUILayout.EndHorizontal();
            GUILayout.Space(12);
            DrawResourceScopes();
            GUILayout.Label("当前页：" + CurrentPage.Name + "\n背包在栈中：" + Ui.IsPageInStack("Inventory") + "\n详情窗口：" + (WindowShowing ? "显示" : "隐藏"), textStyle);
            GUILayout.Box(CurrentPage.Name == "Home" ? "主页  /  Home\n欢迎来到开发者体验大厅" : "背包  /  Inventory\n金币 × " + Coins, buttonStyle, GUILayout.MinHeight(90));
            if (WindowShowing) GUILayout.Box("详情窗口  /  Details\n所属页面：" + window.Parent.Name, buttonStyle, GUILayout.MinHeight(70));
            DrawPageLoadRace();
        }
        private void DrawUser()
        {
            DrawGameServerAuth();
            Heading("用户：可替换 SDK 与完整回调", "模拟 SDK 通过 GGUser 渠道会话运行。登录失败后按登录重试；支付按钮只产生本地事件。UID 保存在独立示例目录，重启后保持一致。");
            GUILayout.Label("UID：" + SimulatedSDK.UID + "\n登录状态：" + (LoggedIn ? "已登录" : "未登录") + "    事件数：" + UserEventCount, textStyle);
            GUILayout.BeginHorizontal();
            Button("登录", () => Login(), !LoggedIn && !ChannelBusy);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Button("注入一次登录失败", () => Login(true), !LoggedIn && !ChannelBusy);
#endif
            Button("登出", Logout, LoggedIn && !ChannelBusy);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            Button("支付成功", () => Pay(ChannelPaymentStatus.Succeeded), LoggedIn && !ChannelBusy);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Button("支付失败", () => Pay(ChannelPaymentStatus.Failed), LoggedIn && !ChannelBusy);
            Button("支付取消", () => Pay(ChannelPaymentStatus.Canceled), LoggedIn && !ChannelBusy);
#endif
            GUILayout.EndHorizontal();
            GUILayout.Label("上次事件：" + LastUserEvent + "\n模拟订单 demo-order，金额 0；不会访问渠道 SDK 或支付服务。", smallStyle);
        }
        private void DrawLua()
        {
            Heading("Lua：修改规则并读取返回值", "在独立 ToLua 状态执行一段规则脚本；修改金币与倍率后重新执行。此例无需启动旧 GameSystem，也不加载业务 Lua 包。");
            luaSource = GUILayout.TextArea(luaSource, new GUIStyle(GUI.skin.textArea) { font = font, fontSize = 16 }, GUILayout.MinHeight(110));
            Button("执行 Lua", RunLua);
            GUILayout.Label(LuaResult, textStyle);
            GUILayout.Label("需要匹配平台的 ToLua 原生插件。此例展示运行时规则变更；正式热更新还需版本清单、下载校验与回滚。", smallStyle);
        }
        public void RunLua()
        {
            try
            {
                using (var lua = new LuaInterface.LuaState())
                {
                    // Generic DoString evaluates a return value without loading Unity Lua modules.
                    LuaResult = lua.DoString<string>(luaSource, "ShowcaseRule") ?? "脚本没有返回值";
                }
                Log(LuaResult);
            }
            catch (Exception e) { LuaResult = "Lua 执行失败：" + e.Message; Log(LuaResult); }
        }
    }
}

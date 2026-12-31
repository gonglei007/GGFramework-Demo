using System.Threading.Tasks;
using UnityEngine;
using static GGFramework.Demo.SkyportUI;
using Choice = GGFramework.Demo.StarResultWindow.Choice;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private void DrawFlight()
        {
            Box(new Rect(0, 0, sky.W, sky.H), Alpha(Ink, .60f));
            if (flight == FlightState.Result)
            {
                var choice = settlement.Draw(sky);
                if (choice != Choice.None) _ = ChooseResultAsync(choice);
                return;
            }
            if (flight == FlightState.Map)
            {
                DrawStarMap();
                return;
            }
            var level = routes.Items[routeIndex];
            sky.Text(new Rect(38, 27, 310, 46), $"{routeIndex+1:00}    /    {level.Title}", 28, Paper, false, true);
            if (flight != FlightState.Landing &&
                sky.Action(new Rect(sky.W-175, 26, 142, 48), flight == FlightState.Loading ? "取消加载" : "返回选关"))
            {
                ReturnToMap();
                return;
            }
            if (!StarConnected)
            {
                DrawStarReconnect();
                return;
            }
            if (flight == FlightState.Playing || flight == FlightState.Landing)
            {
                DrawStarArena();
                return;
            }
            if (Escape()) { ReturnToMap(); return; }
            float x = sky.W / 2, y = sky.H / 2;
            Compass(new Vector2(x, y-93), 86, Gold);
            if (flight == FlightState.Loading)
            {
                sky.Text(new Rect(x-200, y, 400, 60), "正在装载航标…", 26, Mint, true);
                return;
            }
            GUI.DrawTexture(new Rect(x-54, y-147, 108, 108), targetArt, ScaleMode.ScaleToFit);
            sky.Text(new Rect(x-290, y+12, 580, 54), $"{level.Seconds} 秒内点击移动航标 {level.Goal} 次", 28, Paper, true, true);
            sky.Text(new Rect(x-290, y+74, 580, 36), "命中圆心和连续命中加分，点空扣 1 秒", 19, Mint, true);
            if (sky.Action(new Rect(x-150, y+144, 300, 62), "开始挑战", true)) LaunchFlight();
        }

        private void DrawStarMap()
        {
            float w = Mathf.Min(720, sky.W-64), x = (sky.W-w)/2;
            if (Escape() || sky.Action(new Rect(sky.W-181, 28, 146, 48), "返回大厅"))
            {
                LeaveFlight();
                return;
            }
            sky.Text(new Rect(x, 24, 330, 54), "星轨挑战", 36, Paper, false, true);
            sky.Text(new Rect(x, 84, w, 38), flightNotice ?? "选择航线     /     通关解锁下一关", 20, Gold);
            if (progress == null) return;
            if (!StarConnected)
            {
                DrawStarReconnect();
                return;
            }
            if (OnlineEnabled && !AuthBusy && !changingAccount &&
                sky.Action(new Rect(sky.W-342, 28, 148, 48),
                    StarSlot == "pilot-a" ? "账号 A → B" : "账号 B → A"))
            {
                _ = ChangePilotAsync();
                return;
            }
            float step = Mathf.Min(136, (sky.H-164)/routes.Items.Count);
            float top = (sky.H+116-step*routes.Items.Count)/2;
            for (int i = 0; i < routes.Items.Count; ++i)
            {
                var level = routes.Items[i];
                bool open = progress.Unlocked(routes.Items, i);
                int best = progress.Best(level);
                float y = top + i*step;
                Box(new Rect(x, y, w, step-12), Alpha(Ink, .92f), 16);
                float mid = y + (step-12)/2;
                sky.Text(new Rect(x+8, mid-22, 70, 44), $"{i+1:00}", 30, open ? Mint : Mist, true, true);
                sky.Text(new Rect(x+88, mid-36, 280, 36), level.Title, 24, open ? Paper : Mist, false, true);
                sky.Text(new Rect(x+88, mid+2, w-236, 32),
                    $"{level.Goal} 次  /  {level.Seconds} 秒" + (best > 0 ? $"     最高 {best}" : ""), 17, Mist);
                var button = new Rect(x+w-144, mid-25, 124, 50);
                if (!open) sky.Text(button, "未解锁", 18, Mist, true);
                else if (sky.Action(button, best > 0 ? "再挑战" : "出发", best == 0))
                {
                    _ = PrepareFlightAsync(i);
                    return;
                }
            }
        }

        private async Task ChangePilotAsync()
        {
            try
            {
                await SwitchOnlineAccountAsync();
                if (!disposed && StarConnected) OpenStarMap();
            }
            catch (System.Exception error)
            {
                if (!disposed) Log("切换账号失败 · " + error.GetType().Name);
            }
        }

        private void DrawStarReconnect()
        {
            float x = sky.W / 2, y = sky.H / 2;
            bool login = AuthNeedsLogin || online == null;
            string hint = login ? "会话已结束，请返回大厅重新登录" :
                Restoring ? "正在恢复订阅与数据，计时已暂停" : "航线已中断，进度暂时保留";
            sky.Text(new Rect(x-300, y-80, 600, 60), hint, 23, Paper, true, true);
            if (!login && !Restoring && CanTravel &&
                sky.Action(new Rect(x-130, y, 260, 54), "重新连接", true))
                _ = RecoverOnlineAsync("星轨挑战");
            if (sky.Action(new Rect(x-130, y+74, 260, 48), "退出本局并返回大厅"))
                LeaveFlight();
        }

        private void DrawStarArena()
        {
            if (flight == FlightState.Playing &&
                (Escape() || sky.Action(new Rect(sky.W-295, 26, 108, 48), flightPaused ? "继续" : "暂停")))
                flightPaused = !flightPaused;
            var area = new Rect(38, 149, sky.W-76, sky.H-224);
            float fraction = round.Remaining / round.Level.Seconds;
            sky.Text(new Rect(38, 84, area.width, 42),
                $"剩余  {round.Remaining:F1} 秒       命中  {round.Hits} / {round.Level.Goal}       得分  {round.Score}",
                21, Paper, true, true);
            Box(new Rect(38, 132, area.width, 5), Alpha(Mist,.4f));
            Box(new Rect(38, 132, area.width*fraction, 5), fraction > .25f ? Mint : Gold);
            Box(area, Alpha(Ink, .55f), 18);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (OnlineEnabled && flight == FlightState.Playing &&
                sky.Action(new Rect(area.xMax-122, area.yMax+12, 122, 46), "模拟断线", false, 16))
                DropShowcaseSocketFromServer();
#endif
            if (flightPaused)
            {
                sky.Text(area, "已暂停    /    点击继续", 28, Paper, true, true);
                return;
            }
            if (!round.Finished)
            {
                Vector2 p = round.Target(area);
                float r = round.Level.Radius;
                Box(new Rect(p.x-r, p.y-r, 2*r, 2*r), Alpha(Mint,.24f), r);
                Compass(p, r, Gold);
                GUI.DrawTexture(new Rect(p.x-r*.68f, p.y-r*.68f, r*1.36f, r*1.36f), targetArt, ScaleMode.ScaleToFit);
                var e = Event.current;
                if (e.type == EventType.MouseDown && e.button == 0 && area.Contains(e.mousePosition))
                {
                    TapStar(area, e.mousePosition);
                    e.Use();
                }
            }
            if (burstAge < .35f)
                Compass(Rect.NormalizedToPoint(area, burstPoint), 16+burstAge*160, Alpha(Gold, 1-burstAge/.35f));
            sky.Text(new Rect(38, area.yMax+12, area.width, 46),
                flightNotice ?? "点击移动航标", 22, Gold, true, true);
        }

        private async Task ChooseResultAsync(Choice choice)
        {
            if (flight != FlightState.Result || choice == Choice.None) return;
            if (choice == Choice.Home) { LeaveFlight(); return; }
            ReturnToMap();
            if (choice != Choice.Map) await PrepareFlightAsync(routeIndex + (choice == Choice.Next ? 1 : 0));
        }
    }
}

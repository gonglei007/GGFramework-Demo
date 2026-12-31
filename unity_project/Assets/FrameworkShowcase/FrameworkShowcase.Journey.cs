using System;
using System.Threading.Tasks;
using GGFramework.GGClient.Runtime;
using UnityEngine;
using static GGFramework.Demo.SkyportUI;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private const int JourneyTab = 10;
        private const string Training = "训练场", SupplyStation = "补给站";
        private bool InTraining => rooms.CurrentName == Training;
        private string travelTarget, travelNotice;
        private int travelId;
        private int shots, points, lastPoints;
        private float lastShotAt;
        private bool CanTravel => !changingAccount && runtime.State == ClientState.Running && !rooms.IsSwitching;

        private void ResetJourney()
        {
            ++travelId;
            travelTarget = travelNotice = null;
            shots = points = lastPoints = 0;
            packOpen = false;
            inspected = null;
            packIcons.Clear();
            ResetPack();
            receipt = null;
        }

        private async Task TravelAsync(string target, bool fail = false)
        {
            if (!CanTravel || packOpen || !immersive || selected != JourneyTab ||
                target == rooms.CurrentName || (target != Training && target != SupplyStation)) return;
            int attempt = ++travelId;
            travelTarget = target;
            travelNotice = null;
            var session = runtime.SessionContext.Token;
            try
            {
                // Use the existing diagnostic gate so fast cache hits still offer a real cancel point.
                var load = SwitchRoomAsync(target, fail, roomLimit, skipNextStar, pause: !fail);
                skipNextStar = pauseNextRoom = false;
                await load;
                if (!session.IsCurrent || attempt != travelId) return;
                travelNotice = "已抵达" + target;
                Log(travelNotice);
            }
            catch (OperationCanceledException)
            {
                if (session.IsCurrent && attempt == travelId) travelNotice = "已取消，留在原地";
            }
            catch (Exception error)
            {
                if (!session.IsCurrent || attempt != travelId) return;
                travelNotice = "切换失败，原场景已保留";
                Log(travelNotice + " · " + error.Message);
            }
            finally
            {
                if (attempt == travelId) travelTarget = null;
            }
        }

        private void CancelTravel()
        {
            if (travelTarget == null) return;
            ++travelId;
            travelTarget = null;
            travelNotice = "已取消，留在原地";
            rooms.Cancel();
        }

        private bool Shoot(float normalizedDistance)
        {
            if (packOpen || !immersive || selected != JourneyTab || !InTraining || !CanTravel ||
                shots == 3 || !(normalizedDistance >= 0 && normalizedDistance <= 1)) return false;
            ++shots;
            lastPoints = (normalizedDistance <= .22f ? 10 : normalizedDistance <= .58f ? 6 : 3)
                + (equipped == null ? 0 : 2);
            points += lastPoints;
            lastShotAt = Time.unscaledTime;
            travelNotice = null;
            return true;
        }

        private void DrawJourney()
        {
            float w = sky.W, h = sky.H;
            bool busy = rooms.IsSwitching || travelTarget != null;
            float x = sky.Tall ? 34 : w*.055f;
            float y = sky.Tall ? h-368 : Mathf.Max(115,(h-368)/2);
            if (sky.Tall) Box(new Rect(0,y-20,w,h-y+20),Alpha(Ink,.94f));
            if (busy)
            {
                DrawCrossing();
                return;
            }
            if (sky.Action(new Rect(30,25,145,48),"‹  返回空港") || Escape())
            {
                SelectShowcaseTab(0);
                return;
            }
            if (sky.Action(new Rect(w-325,25,130,48),"角色背包")) { EnterPack(); return; }
            if (sky.Action(new Rect(w-184,25,154,48),"开发者工具")) { immersive = false; return; }

            var view = ActiveLoad?.View;
            string title = view ? view.Data.title : "晴空航线";
            string next = InTraining ? SupplyStation : Training;
            sky.Text(new Rect(x,y,365,28),"晴空港    /    场景切换",17,Gold,false,true);
            sky.Text(new Rect(x-3,y+26,310,78),title,58,Paper,false,true);
            if (view) GUI.DrawTexture(new Rect(x+210,y+43,45,45),view.Emblem);
            string status = !CanTravel ? "请在开发者工具恢复运行后启程" :
                travelNotice ?? (InTraining ? "点击靶心，越靠近中心得分越高" :
                    view ? view.Data.objective : "前往补给站挑选装备，或直接挑战靶场");
            sky.Text(new Rect(x,y+110,390,34),status,18,Mint);
            if (InTraining)
            {
                DrawChallenge();
                sky.Text(new Rect(x,y+147,387,30),$"三发挑战    {shots} / 3      得分   {points}      {Gear}",17,Paper);
            }
            else sky.Text(new Rect(x,y+147,395,30),"当前装备    /    "+Gear,17,Paper);

            if (CanTravel)
            {
                bool shop = !InTraining && view;
                string action = InTraining ? "进入试射场" : shop ? "打开商店" : "前往补给站";
                if (sky.Action(new Rect(x,y+194,318,55),action,true))
                {
                    if (!InTraining && !shop) _ = TravelAsync(SupplyStation);
                    else OpenDestination(InTraining ? EffectsTab : ShopTab);
                    return;
                }
                if (sky.Action(new Rect(x,y+262,158,47),"前往"+next)) _ = TravelAsync(next);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (sky.Action(new Rect(x+169,y+262,149,47),"模拟切场失败",false,16)) _ = TravelAsync(next,true);
#endif
            }
            if (view && ActiveLoad != null)
                sky.Text(new Rect(x,y+318,380,28),$"持有 {ActiveLoad.Holds} / 5    ·    降级 {ActiveLoad.Deferred}",15,Mist);
        }

        private void DrawCrossing()
        {
            float x = (sky.W-510)/2, y = (sky.H-286)/2;
            Box(new Rect(0,0,sky.W,sky.H),Alpha(Ink,.48f));
            Box(new Rect(x,y,510,286),Alpha(Ink,.97f),10);
            var pending = PendingLoad;
            bool boarding = pending?.Paused == true;
            string destination = travelTarget ?? "下一站";
            sky.Text(new Rect(x,y+24,510,45),"前往"+destination,27,Gold,true,true);
            sky.Text(new Rect(x,y+76,510,36),$"资源准备   {pending?.Completed ?? 0} / 5     ·     当前停靠  {rooms.CurrentName ?? "晴空港"}",18,Paper,true);
            Box(new Rect(x+34,y+135,442,6),Alpha(Mist,.3f));
            if (rooms.Progress > 0) Box(new Rect(x+34,y+135,442*rooms.Progress,6),Mint);
            if (sky.Action(new Rect(x+34,y+193,169,54),"取消切换") || Escape())
            {
                if (travelTarget != null) CancelTravel();
                else rooms.Cancel();
                return;
            }
            var slot = new Rect(x+220,y+193,256,54);
            if (!boarding) sky.Text(slot,"正在装载…",18,Mist,true);
            else if (sky.Action(slot,"确认启程",true)) pending.Pause = false;
        }

        private void DrawChallenge()
        {
            var p = sky.Point(.725f,.46f);
            float radius = sky.PaintingHeight*.124f;
            var area = new Rect(p.x-radius,p.y-radius,radius*2,radius*2);
            float distance = Vector2.Distance(Event.current.mousePosition,p)/radius;
            if (shots < 3)
            {
                if (distance <= 1) Compass(Event.current.mousePosition,15,Paper);
                if (GUI.Button(area,GUIContent.none,GUIStyle.none)) Shoot(distance);
            }
            float age = Time.unscaledTime-lastShotAt;
            if (shots > 0 && age < .65f)
            {
                float size = radius*(.28f+age);
                GUI.DrawTexture(new Rect(p.x-size,p.y-size,2*size,2*size),Texture2D.whiteTexture,
                    ScaleMode.StretchToFill,true,0,Alpha(Paper,1-age/.65f),3,size);
            }
            var label = new Rect(p.x-117,p.y+radius+34,234,48);
            if (shots == 3)
            {
                if (sky.Action(label,$"{points} 分   /   再来一轮")) shots = points = lastPoints = 0;
            }
            else
            {
                Box(label,Alpha(Ink,.88f),6);
                sky.Text(label,shots == 0 ? "点击靶心开始挑战" : $"+{lastPoints} 分    ·    剩余 {3-shots} 发",17,Gold,true,true);
            }
        }
    }
}

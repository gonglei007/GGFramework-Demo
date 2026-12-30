using System.Collections.Generic;
using UnityEngine;
using static GGFramework.Demo.SkyportUI;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private sealed class Supply
        {
            internal readonly string Id, Name, Icon;
            internal int Count;
            internal Supply(string id, string name, string icon)
            {
                Id = id;
                Name = name;
                Icon = icon;
            }

            internal string Effect => Icon switch
            {
                "Shield" or "Crystal" => ShowcaseHitScope.Ring,
                "Star" => ShowcaseHitScope.Trail,
                _ => ShowcaseHitScope.Hit
            };
            internal string EffectName => Effect == ShowcaseHitScope.Ring ? "冲击波" :
                Effect == ShowcaseHitScope.Trail ? "方向火花" : "命中火花";
        }

        private readonly List<Supply> cargo = new();
        private readonly Dictionary<string, Texture2D> packIcons = new();
        private Supply equipped, inspected;
        private bool packOpen, priorInventory, priorDetails;
        private string Gear => equipped?.Name ?? "未装备";

        private void EnterPack()
        {
            if (packOpen || PageLoadBusy || changingAccount || rooms.IsSwitching) return;
            priorInventory = CurrentPage?.Name == "Inventory";
            priorDetails = WindowShowing;
            if (priorDetails) HideDetails();
            if (!priorInventory) OpenInventory();
            packOpen = true;
            // Borrow imported pixels only while this page is visible. A previous shop
            // batch may already have released all its copies.
            foreach (var item in cargo)
                if (!packIcons.ContainsKey(item.Icon))
                    packIcons[item.Icon] = Resources.Load<Texture2D>(ShopPath + item.Icon);
        }

        private void LeavePack()
        {
            if (!packOpen) return;
            packOpen = false;
            packIcons.Clear();
            inspected = null;
            if (!priorInventory) Back(); // GGUI dismisses the window owned by this page.
            else if (WindowShowing) HideDetails();
            if (priorDetails) ShowDetails();
        }

        private void InspectSupply(Supply item)
        {
            if (!packOpen || !cargo.Contains(item)) return;
            inspected = item;
            if (!WindowShowing) ShowDetails();
        }

        private void EquipSupply()
        {
            if (!packOpen || !WindowShowing || inspected == null || !cargo.Contains(inspected)) return;
            equipped = equipped == inspected ? null : inspected;
            armed = null;
            HideDetails();
            inspected = null;
        }

        private void DrawPack()
        {
            float w = sky.W, h = sky.H;
            Box(new Rect(0,0,w,h),Alpha(Ink,.73f));
            float width = Mathf.Min(w-64,1050), height = Mathf.Min(h-72,780);
            float x = (w-width)/2, y = (h-height)/2, bottom = y+height;
            if (WindowShowing && inspected != null)
            {
                DrawSupplyDetail(inspected);
                return;
            }
            sky.Text(new Rect(x,y,width-180,56),"飞行员背包",34,Paper,false,true);
            if (sky.Action(new Rect(x+width-151,y,151,50),"返回  ×") || Escape())
            {
                LeavePack();
                return;
            }
            sky.Text(new Rect(x,y+66,width,36),$"当前装备   /   {Gear}        试购额度   {remaining} / {Allowance}",19,Mint);
            Box(new Rect(x,y+117,width,1),Alpha(Gold,.58f));
            float dx = (width+12)/4, dy = (height-248)/2;
            for (int i = 0; i < 8; ++i)
            {
                var r = new Rect(x+dx*(i%4),y+141+dy*(i/4),dx-12,dy-12);
                if (i >= cargo.Count)
                {
                    Box(r, Alpha(Ink,.72f),7);
                    Compass(r.center,14,Alpha(Mist,.23f));
                    continue;
                }
                var item = cargo[i];
                bool worn = item == equipped;
                Box(r,worn ? Gold : Alpha(Mist,r.Contains(Event.current.mousePosition) ? .85f : .32f),7);
                Box(new Rect(r.x+2,r.y+2,r.width-4,r.height-4),new Color32(18,52,70,255),6);
                float size = Mathf.Min(r.width*.6f,r.height-79,120);
                if (packIcons[item.Icon] is Texture2D icon)
                    GUI.DrawTexture(new Rect(r.center.x-size/2,r.center.y-size/2-4,size,size),icon);
                sky.Text(new Rect(r.x+10,r.y+6,r.width-14,26),worn ? $"已装备  × {item.Count}" : $"× {item.Count}",16,worn ? Gold : Mint);
                sky.Text(new Rect(r.x,r.yMax-44,r.width,38),item.Name,18,Paper,true,true);
                if (GUI.Button(r,GUIContent.none,GUIStyle.none)) { InspectSupply(item); return; }
            }
            sky.Text(new Rect(x,bottom-104,width,36),cargo.Count == 0 ? "行囊还是空的。去补给站挑选第一件装备吧。" :
                "点击物品查看详情。装备后可获得训练加分，并改变试射特效。",16,Mist);
            float step = (width+12)/3;
            if (sky.Action(new Rect(x,bottom-54,step-12,54),"补给站"))
            {
                LeavePack();
                OpenDestination(ShopTab);
                return;
            }
            if (sky.Action(new Rect(x+step,bottom-54,step-12,54),"重置行囊"))
            {
                ResetPack();
                packIcons.Clear();
                return;
            }
            if (sky.Action(new Rect(x+step*2,bottom-54,step-12,54),"去训练",true))
            {
                LeavePack();
                OpenDestination(JourneyTab);
                if (!InTraining) _ = TravelAsync(Training);
            }
        }

        private void DrawSupplyDetail(Supply item)
        {
            float x = (sky.W-490)/2, y = (sky.H-478)/2;
            Box(new Rect(x,y,490,478),Gold,10);
            Box(new Rect(x+2,y+2,486,474),Ink,9);
            sky.Text(new Rect(x,y+24,490,36),"装备详情    /    持有 "+item.Count,18,Mist,true);
            if (packIcons[item.Icon] is Texture2D icon)
                GUI.DrawTexture(new Rect(x+178,y+88,134,134),icon);
            sky.Text(new Rect(x,y+244,490,46),item.Name,29,Gold,true,true);
            sky.Text(new Rect(x,y+306,490,33),"训练每次命中 +2 分    /    试射 · "+item.EffectName,18,Paper,true);
            if (sky.Action(new Rect(x+28,y+386,153,57),"返回背包") || Escape())
            {
                HideDetails();
                inspected = null;
                return;
            }
            if (sky.Action(new Rect(x+197,y+386,265,57),equipped == item ? "卸下" : "装备",true)) EquipSupply();
        }
    }
}

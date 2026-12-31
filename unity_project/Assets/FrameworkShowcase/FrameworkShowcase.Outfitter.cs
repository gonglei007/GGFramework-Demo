using UnityEngine;
using static GGFramework.Demo.SkyportUI;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private const int EffectsTab = 9;
        private bool immersive;
        private bool HasDestination => selected == ShopTab || selected == EffectsTab || selected == JourneyTab;

        private void OpenDestination(int tab)
        {
            SelectShowcaseTab(tab);
            immersive = HasDestination;
            if (tab == EffectsTab) PrepareRange();
        }

        private void DrawDestination()
        {
            float w = sky.W, h = sky.H;
            if (selected == JourneyTab)
            {
                DrawJourney();
                return;
            }
            Box(new Rect(0, 0, w, h), Alpha(Ink, .57f));
            if (sky.Action(new Rect(30, 25, 145, 48), "‹  返回空港") || Escape())
            {
                SelectShowcaseTab(0);
                return;
            }
            if (sky.Action(new Rect(w-184, 25, 154, 48), "开发者工具"))
            {
                immersive = false;
                return;
            }
            bool shop = selected == ShopTab;
            sky.Text(new Rect(180, 16, w-365, 62), shop ? "空港补给站" : "星辉试射场", 31, Paper, true, true);
            float width = Mathf.Min(w - 60, 1280);
            var area = new Rect((w-width)/2, 104, width, Mathf.Min(h-138, 900));
            if (shop) DrawOutfitter(area);
            else DrawRange(area);
        }

        // A local fitting session. The same ID can represent a different item in V2.
        // Keep values only, never a catalog row, icon or Groups lease.
        private const int Allowance = 200;
        private int remaining = Allowance;
        private int featuredIndex;
        private string receipt;
        private static readonly string[] shelves = { "V1", "V2", "Market" };
        private static readonly string[] shelfNames = { "日常补给", "远航精选", "空港集市" };
        private Supply Packed(ShopProduct item) => cargo.Find(s => s.Id == item.Id && s.Name == item.Name);
        private int Owned(ShopProduct item) => Packed(item)?.Count ?? 0;

        private bool TryPack(ShopProduct item)
        {
            if (packOpen || !immersive || selected != ShopTab || Catalog == null || item == null ||
                !Catalog.TryGet(item.Id, out var current) || current != item ||
                !IconFor(item.Id) || remaining < item.Price) return false;
            remaining -= item.Price;
            var supply = Packed(item);
            if (supply == null) cargo.Add(supply = new Supply(item.Id, item.Name, item.Icon));
            supply.Count++;
            receipt = $"已装入 {item.Name}   −{item.Price}";
            return true;
        }

        private void ResetPack()
        {
            remaining = Allowance;
            cargo.Clear();
            equipped = null;
            armed = null;
            receipt = "已清空行囊，试购额度已恢复";
        }

        private void DrawOutfitter(Rect a)
        {
            bool narrow = sky.Tall;
            float step = Mathf.Min(151, (a.width - 202) / 3);
            Box(new Rect(a.x, a.y, a.width, 62), Alpha(Ink, .91f), 8);
            for (int i = 0; i < shelves.Length; ++i)
            {
                var r = new Rect(a.x+5+step*i, a.y+5, step-4, 52);
                bool active = Catalog?.Version == shelves[i];
                if (active || r.Contains(Event.current.mousePosition)) Box(r, Alpha(Gold, active ? .18f : .09f), 5);
                if (active) Box(new Rect(r.x+12, r.yMax-2, r.width-24, 2), Gold);
                sky.Text(r, shelfNames[i], 19, active ? Gold : Paper, true, active);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none) && !active)
                {
                    LoadCatalog(shelves[i]);
                    return;
                }
            }
            sky.Text(new Rect(a.xMax-199,a.y,196,62), $"试购额度   {remaining} / {Allowance}", 18, Mint, true, true);
            if (Catalog == null)
            {
                sky.Text(new Rect(a.x,a.y+98,a.width,45), "货架暂不可用，请重新选择货架", 19, Paper, true);
                return;
            }
            var items = Catalog.Items;
            var batch = ShopBatch;
            float y = a.y + 81;
            float body = a.height-81;
            float detail = narrow ? 218 : Mathf.Min(a.width * .32f, 375);
            var shelf = new Rect(a.x, y, narrow ? a.width : a.width-detail-22, narrow ? body-detail-20 : body);
            var panel = narrow ? new Rect(a.x,a.yMax-detail,a.width,detail) : new Rect(a.xMax-detail,y,detail,body);
            float foot = shelf.yMax-66;
            int columns = items.Count > 2 ? 4 : 2;
            int rows = items.Count > 4 ? 2 : 1;
            float dx = (shelf.width + 12)/columns, dy = (foot-shelf.y)/rows;
            for (int i = 0; i < items.Count; ++i)
            {
                var r = new Rect(shelf.x+i%columns*dx, shelf.y+i/columns*dy, dx-12, dy-12);
                DrawStock(r, items[i], i);
            }

            Box(new Rect(shelf.x,foot,shelf.width,66), Alpha(Ink,.94f), 7);
            bool reload = batch == null || batch.Failed.Count > 0;
            string state = batch == null ? "已停止" : batch.Failed.Count > 0 ? $"缺图 {batch.Failed.Count}" :
                ShopPending > 0 ? "上架中" : "已上架";
            sky.Text(new Rect(shelf.x+18,foot+4,shelf.width-160,37),
                $"{Catalog.Version}    /    {state}   {ShopHolds} / {items.Count}", 16, Mist);
            var bar = new Rect(shelf.x+18, foot+45, shelf.width-168, 4);
            Box(bar, Alpha(Mist,.25f));
            if (ShopHolds > 0) Box(new Rect(bar.x,bar.y,bar.width*ShopHolds/items.Count,4), Mint);
            if (reload || ShopPending > 0)
            {
                if (sky.Action(new Rect(shelf.xMax-131,foot+11,118,44), reload ? "重新加载" : "取消加载", false, 16))
                {
                    if (reload) BindShop();
                    else CancelShopBatch();
                    return;
                }
            }
            else sky.Text(new Rect(shelf.xMax-146,foot,142,66), "选择物品试购", 16, Mint, true);
            if (items.Count > 0) DrawPacking(panel, items[featuredIndex], narrow);
        }

        private void DrawStock(Rect r, ShopProduct item, int index)
        {
            bool focus = index == featuredIndex;
            var accent = focus ? Gold : r.Contains(Event.current.mousePosition) ? Mint : Alpha(Mist,.34f);
            Box(r, accent, 8);
            Box(new Rect(r.x+2,r.y+2,r.width-4,r.height-4), focus ? new Color32(31,69,84,255) : Ink, 7);
            float size = Mathf.Min(r.width*.68f, r.height-91, 144);
            var p = new Vector2(r.center.x, r.y+(r.height-59)*.5f);
            Box(new Rect(p.x-size*.6f,p.y-size*.6f,size*1.2f,size*1.2f), Alpha(Mist,.08f),size);
            var icon = IconFor(item.Id);
            if (icon)
                GUI.DrawTexture(new Rect(p.x-size/2,p.y-size/2,size,size), icon, ScaleMode.ScaleToFit);
            else sky.Text(new Rect(r.x,p.y-18,r.width,36),
                ShopBatch == null ? "已停止" : ShopBatch.Failed.Contains(item.Id) ? "缺图" : "加载中", 16, Mist, true);
            sky.Text(new Rect(r.x,r.yMax-67,r.width,30),item.Name,18,Paper,true,true);
            sky.Text(new Rect(r.x,r.yMax-37,r.width,28),$"{item.Price} 金币",16,Gold,true);
            if (Owned(item) > 0) sky.Text(new Rect(r.x+10,r.y+4,68,24),$"× {Owned(item)}",16,Mint);
            if (GUI.Button(r, GUIContent.none, GUIStyle.none))
            {
                featuredIndex = index;
                receipt = null;
            }
        }

        private void DrawPacking(Rect r, ShopProduct item, bool narrow)
        {
            Box(r,Alpha(Ink,.95f),8);
            float x = r.x+22, w = r.width-44, y = r.y+16;
            if (!narrow)
            {
                Compass(new Vector2(x+18,y+23),14,Gold);
                sky.Text(new Rect(x+53,y,w-53,46),"飞行行囊",21,Gold,false,true);
                y += 69;
                Box(new Rect(x,y,w,1),Alpha(Gold,.35f));
                y += 20;
            }
            sky.Text(new Rect(x,y,w,40),item.Name,25,Paper,false,true);
            sky.Text(new Rect(x,y+45,w,30),$"单价 {item.Price} 金币    /    持有 {Owned(item)}",17,Mist);
            string hint = item.Related == null ? "本次大厅有效，不扣除大厅金币" : "推荐搭配  ·  " + Catalog.Get(item.Related).Name;
            sky.Text(new Rect(x,y+80,w,30),hint,16,Mist);
            sky.Text(new Rect(x,y+116,w,32),receipt ?? "试购仅使用本地额度",16,Mint);
            float left = narrow ? r.center.x+18 : x;
            float width = narrow ? r.xMax-left-22 : w;
            float bottom = r.yMax-21;
            bool loaded = IconFor(item.Id);
            bool enough = remaining >= item.Price;
            if (loaded && enough)
            {
                if (sky.Action(new Rect(left,bottom-117,width,56),"试购",true,20)) TryPack(item);
            }
            else sky.Text(new Rect(left,bottom-117,width,56),!enough ? "试购额度不足" : "等待图标就绪",18,Gold,true);
            if (sky.Action(new Rect(left,bottom-49,width,49),"打开背包",false,17)) EnterPack();
        }
    }
}

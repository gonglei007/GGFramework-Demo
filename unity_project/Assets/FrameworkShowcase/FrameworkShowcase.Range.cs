using System;
using UnityEngine;
using static GGFramework.Demo.SkyportUI;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private bool rangeOwnsScene;
        private ShowcaseEffectRecipe armed;
        private static readonly string[] categories = { "命中特效", "镜头动效", "全屏动效" };

        private bool RangeReady => !loadingHit && (leavingHitScene == null || leavingHitScene.isDone);

        private bool Fire(ShowcaseEffectRecipe recipe)
        {
            if (packOpen || !immersive || selected != EffectsTab || !RangeReady || recipe == null) return false;
            try
            {
                if (hitScope == null)
                {
                    OpenHitScene();
                    rangeOwnsScene = true;
                }
                armed = recipe;
                if (recipe.IsPrefab) PlayFromUi(recipe.Id, recipe.Label);
                else hitScope.PlayMotion(recipe.Id);
                return true;
            }
            catch (Exception e)
            {
                Log(hitStatus = e.Message);
                return false;
            }
        }

        // Entry can be covered by diagnostics or running without GUI repaints.
        private void PrepareRange()
        {
            EnsureRecipes();
            if (effectCatalog == null) return;
            if (armed == null && equipped != null)
                foreach (var recipe in effectCatalog.Recipes)
                    if (recipe.Id == equipped.Effect) armed = recipe;
            armed ??= effectCatalog.Recipes[0];
        }

        private void DrawRange(Rect a)
        {
            if (effectCatalog == null)
            {
                sky.Text(a, effectCatalogError, 17, Paper, true);
                return;
            }
            bool narrow = sky.Tall;
            float width = narrow ? a.width : Mathf.Min(370,a.width*.32f);
            var rail = narrow ? new Rect(a.x,a.yMax-310,width,310) : new Rect(a.xMax-width,a.y,width,a.height);
            var field = narrow ? new Rect(a.x,a.y,a.width,a.height-330) : new Rect(a.x,a.y,a.width-width-22,a.height);
            Box(field,Alpha(Ink,.94f),8);
            sky.Text(new Rect(field.x+22,field.y+9,field.width-187,54), armed.Label,23,Gold,false,true);
            if (lastHit?.IsPlaying == true && sky.Action(new Rect(field.xMax-149,field.y+13,130,44),"提前停止",false,16))
                StopHit();

            var viewport = new Rect(field.x+12,field.y+71,field.width-24,field.height-166);
            Box(viewport,new Color(.05f,.09f,.15f),5);
            var scope = hitScope;
            if (scope?.Preview is RenderTexture image)
                GUI.DrawTexture(viewport,image,ScaleMode.ScaleToFit,false);
            DrawSight(viewport);
            if (GUI.Button(viewport, GUIContent.none, GUIStyle.none)) Fire(armed);
            string hint = !RangeReady ? "准备中…" : scope == null ? "点击靶心试射，或选择下方动效" :
                "点击靶心再次播放  ·  " + armed.Label;
            if (!narrow && scope == null) hint = "点击靶心试射，或选择右侧动效";
            sky.Text(new Rect(field.x,field.yMax-87,field.width,40),hint,19,Paper,true,true);
            string stats = scope == null ? "首次试射时加载资源" :
                $"资源读取 {scope.Reads} 次    /    播放中 {scope.Player.ActiveCount}    /    可复用 {scope.Player.CountIdle(lastEffect)}";
            sky.Text(new Rect(field.x,field.yMax-46,field.width,32),stats,16,Mist,true);
            Box(rail,Alpha(Ink,.94f),8);
            float row = rail.height/3;
            for (int group = 0; group < 3; ++group)
            {
                float top = rail.y + group*row;
                sky.Text(new Rect(rail.x+21,top+4,width-44,37),categories[group],17,Mint,false,true);
                int count = 0;
                foreach (var recipe in effectCatalog.Recipes)
                    if (Category(recipe) == group) count++;
                int i = 0;
                float step = (rail.width - 30)/Mathf.Max(count,1);
                foreach (var recipe in effectCatalog.Recipes)
                {
                    if (Category(recipe) != group) continue;
                    var r = narrow ? new Rect(rail.x+18+step*i,top+42,step-7,51) :
                        new Rect(rail.x+18,top+43+i*(row-51)/count,width-36,(row-51)/count-5);
                    bool on = recipe == armed;
                    bool hover = r.Contains(Event.current.mousePosition) && RangeReady;
                    Box(r, on ? Gold : Alpha(Mist, hover ? .31f : .13f),5);
                    sky.Text(r,recipe.Label,17,on ? Ink : Paper,true,on);
                    if (GUI.Button(r,GUIContent.none,GUIStyle.none)) Fire(recipe);
                    i++;
                }
            }
        }

        private static int Category(ShowcaseEffectRecipe recipe) => recipe.IsPrefab ? 0 : recipe.IsCamera ? 1 : 2;

        private static void DrawSight(Rect view)
        {
            var center = view.center;
            float radius = Mathf.Min(view.height*.36f, view.width*.21f);
            bool over = view.Contains(Event.current.mousePosition);
            var tint = over ? Gold : Mint;
            for (int ring = 1; ring <= 3; ++ring)
            {
                float r = radius * ring / 3;
                GUI.DrawTexture(new Rect(center.x-r,center.y-r,r*2,r*2),Texture2D.whiteTexture,
                    ScaleMode.StretchToFill,true,0,Alpha(tint,.25f),1,r);
            }
            for (int i = 0; i < 48; ++i)
            {
                float angle = i * Mathf.PI/24;
                var v = new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                bool major = i%12 == 0;
                Line(center+v*(radius+4),center+v*(radius+(major ? 19 : 9)),Alpha(tint,major ? .9f : .36f),major ? 3 : 1);
            }
            Compass(center,over ? 12 : 9, Gold);
        }
    }
}

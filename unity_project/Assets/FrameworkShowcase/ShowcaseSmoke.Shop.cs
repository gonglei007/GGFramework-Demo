using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace GGFramework.Demo
{
    public static partial class ShowcaseSmoke
    {
        private static IEnumerator ExerciseShop(FrameworkShowcase demo, List<string> passed)
        {
            demo.SelectShowcaseTab(FrameworkShowcase.ShopTab);
            Check(demo.ShopPending == 2 && demo.ShopHolds == 0 && demo.IconHolds("kit") == 0,
                "Groups pending shop subscriptions are not holds", passed);
            var initial = demo.Catalog;
            Check(initial.Version == "V1" && initial.Get("kit").Price == 20 &&
                initial.Get(initial.Get("kit").Related).Name == "潮汐水晶",
                "Config reads typed shop rows and forward references", passed);
            yield return Until(() => demo.IconFor("kit") && demo.IconFor("gem"), "V1 icons");
            var original = demo.IconFor("kit");
            Check(original.name == "Tonic" && demo.ShopHolds == 2 && demo.ShopPending == 0 &&
                demo.IconHolds("kit") == 1 && demo.IconHolds("gem") == 1, "Config owns loaded shop icons", passed);

            Check(demo.LoadCatalog("V2") && demo.Catalog != initial && demo.Catalog.Get("kit").Price == 65 &&
                demo.Catalog.Get("kit").Name == "远航护盾" && !demo.Catalog.TryGet("gem", out _) &&
                initial.Get("kit").Price == 20, "Config swaps the entire catalog immediately", passed);
            yield return Until(() => !original && demo.IconFor("kit") && demo.IconFor("star"), "V2 replacement");
            var stable = demo.Catalog;
            var shield = demo.IconFor("kit");
            foreach (var invalid in new Dictionary<string, string>
            {
                { "Duplicate", "Duplicate ID" }, { "Missing", "price" }, { "Broken", "unknown" }
            })
                Check(!demo.LoadCatalog(invalid.Key) && demo.ShopStatus.Contains(invalid.Value) &&
                    stable == demo.Catalog && demo.IconFor("kit") == shield && shield.name == "Shield" &&
                    demo.ShopHolds == 2, "Config preserves V2 and icons on " + invalid.Key, passed);

            int ignored = demo.IgnoredShopIcons;
            demo.LoadCatalog("V1");
            demo.LoadCatalog("V2");
            yield return Until(() => demo.IgnoredShopIcons == ignored + 2 && demo.IconFor("kit") &&
                demo.IconFor("star"), "Discard pending V1 icons");
            Check(!shield && demo.IconFor("kit").name == "Shield" && !demo.IconFor("gem") && demo.ShopHolds == 2,
                "Config ignores old icons across rapid swaps", passed);

            ignored = demo.IgnoredShopIcons;
            demo.LoadCatalog("V1");
            demo.SelectShowcaseTab(0);
            yield return Until(() => demo.IgnoredShopIcons == ignored + 2, "Discard icons after leaving shop");
            Check(!demo.IconFor("kit") && demo.ShopHolds == 0 && demo.ShopPending == 0 && demo.IconHolds("kit") == 0, "Config closes pending shop without late writes", passed);
            demo.SelectShowcaseTab(FrameworkShowcase.ShopTab);
            yield return Until(() => demo.IconFor("kit") && demo.IconFor("gem"), "Reopened shop icons");
            var restored = demo.IconFor("kit");
            Check(demo.IconHolds("kit") == 1 && demo.IconHolds("gem") == 1 && demo.IconHolds("star") == 0,
                "Groups reopened shop owns only current icons", passed);
            demo.SelectShowcaseTab(0);
            yield return null;
            Check(!restored && demo.ShopHolds == 0, "Config releases icons on page exit and reopen", passed);
        }
    }
}

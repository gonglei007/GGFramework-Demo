using System.Collections;
using System.Collections.Generic;
using GGFramework.Demo.Orchestration;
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
            yield return demo.QuickShopSwap();
            yield return Until(() => demo.IgnoredShopIcons == ignored + 2 && demo.IconFor("kit") &&
                demo.IconFor("star"), "Discard pending V1 icons");
            Check(!shield && demo.IconFor("kit").name == "Shield" && !demo.IconFor("gem") && demo.ShopHolds == 2,
                "Config ignores old icons across rapid swaps", passed);

            ignored = demo.IgnoredShopIcons;
            demo.LoadCatalog("V1", pauseAfter: 0);
            yield return Until(() => demo.ShopBatch.Running == 2, "V1 pending before exit");
            demo.SelectShowcaseTab(0);
            yield return Until(() => demo.IgnoredShopIcons == ignored + 2, "Discard icons after leaving shop");
            Check(!demo.IconFor("kit") && demo.ShopHolds == 0 && demo.ShopPending == 0 && demo.IconHolds("kit") == 0, "Config closes pending shop without late writes", passed);
            demo.SelectShowcaseTab(FrameworkShowcase.ShopTab);
            yield return Until(() => demo.IconFor("kit") && demo.IconFor("gem"), "Reopened shop icons");
            var restored = demo.IconFor("kit");
#if !GG_DEMO_NO_DIAGNOSTICS
            var catalogSample = demo.CaptureDiagnostics();
#endif
            Check(demo.IconHolds("kit") == 1 && demo.IconHolds("gem") == 1 && demo.IconHolds("star") == 0,
                "Groups reopened shop owns only current icons", passed);
            demo.SelectShowcaseTab(0);
            yield return null;
#if !GG_DEMO_NO_DIAGNOSTICS
            Check(catalogSample.Shop == 2 && demo.CaptureDiagnostics().Shop == 0 && !restored,
                "Diagnostics observe the shop without extending an icon lifetime", passed);
#endif
            Check(!restored && demo.ShopHolds == 0, "Config releases icons on page exit and reopen", passed);
            yield return ExerciseIconBatches(demo, passed);
        }

        private static IEnumerator ExerciseIconBatches(FrameworkShowcase demo, List<string> passed)
        {
            demo.SelectShowcaseTab(FrameworkShowcase.ShopTab);
            demo.LoadCatalog("Market", pauseAfter: 0);
            var batch = demo.ShopBatch;
            yield return Until(() => batch.Running == 2, "Two held market requests");
            Check(batch.Total == 8 && batch.Peak == 2 && batch.Started == 2 && batch.Completed == 0 &&
                batch.Leases.Count == 2 && demo.ShopHolds == 0 && demo.ShopPending == 8,
                "Shop batch holds two pending reads and queues six", passed);
            batch.PauseAfter = -1;
            yield return Until(() => batch.Completed == 8, "Market queue drains");
            Check(batch.Peak == 2 && demo.ShopHolds == 8 && demo.ShopPending == 0,
                AsyncDemo.Provider == null ? "Shop batch uses coroutine fallback for limited icon dispatch" :
                    "Shop batch uses CsAsync for limited icon dispatch", passed);

            demo.BindShop(missingFirst: true);
            batch = demo.ShopBatch;
            yield return Until(() => batch.Completed == 8, "Skip missing market icon");
            Check(batch.Failed.SetEquals(new[] { "kit" }) && !demo.IconFor("kit") && demo.IconHolds("kit") == 0 &&
                demo.IconFor("compass") && demo.ShopHolds == 7 && batch.Leases.Count == 7 && demo.ShopPending == 0,
                "Shop batch continues after a missing icon without a phantom hold", passed);
            var previous = demo.IconFor("gem");
            demo.BindShop();
            yield return Until(() => demo.ShopPending == 0 && !previous, "Retry market icons");
            Check(demo.ShopHolds == 8 && demo.ShopBatch.Failed.Count == 0 && demo.IconHolds("kit") == 1 &&
                demo.IconHolds("gem") == 1, "Shop batch retry releases the old copies and owns all eight icons", passed);

            demo.SetShopLimit(1);
            yield return Until(() => demo.ShopPending == 0, "Serial market icons");
            Check(demo.ShopBatch.Peak == 1 && demo.ShopHolds == 8, "Shop batch serial mode peaks at one", passed);
            demo.SetShopLimit(4);
            yield return Until(() => demo.ShopPending == 0, "Four market slots");
            Check(demo.ShopBatch.Peak == 4 && demo.ShopHolds == 8 && demo.IconFor("kit") != demo.IconFor("elixir") &&
                demo.IconHolds("kit") == 1 && demo.IconHolds("elixir") == 1, "Shop batch four slots complete with independent icon holds", passed);

            demo.SetShopLimit(2);
            batch = demo.ShopBatch;
            batch.PauseAfter = 2;
            yield return Until(() => batch.Completed == 2 && batch.Running == 2, "Hold third and fourth icons");
            var copies = new List<Texture2D>(batch.Icons.Values);
            int ignored = demo.IgnoredShopIcons;
            bool held = copies.Count == 2 && copies.TrueForAll(icon => icon);
            demo.CancelShopBatch();
            yield return Until(() => demo.IgnoredShopIcons == ignored + 2 && copies.TrueForAll(icon => !icon), "Discard cancelled icon callbacks");
            Check(held && batch.Started == 4 && batch.Leases.Count == 0 && demo.ShopBatch == null &&
                demo.ShopPending == 0 && demo.ShopHolds == 0 && demo.IconHolds("kit") == 0,
                "Shop batch cancellation stops queued work and releases partial results", passed);

            demo.BindShop(pauseAfter: 0);
            batch = demo.ShopBatch;
            yield return Until(() => batch.Running == 2, "Exit during market load");
            ignored = demo.IgnoredShopIcons;
            demo.SelectShowcaseTab(0);
            demo.SelectShowcaseTab(FrameworkShowcase.ShopTab);
            yield return Until(() => demo.ShopPending == 0 && demo.IgnoredShopIcons == ignored + 2, "Market reopen");
            Check(batch.Started == 2 && batch.Leases.Count == 0 && demo.ShopHolds == 8 &&
                demo.IconHolds("kit") == 1 && demo.IconHolds("gem") == 1 && demo.IconHolds("compass") == 1,
                "Shop batch exit isolates late callbacks from the reopened catalog", passed);
            demo.LoadCatalog("V1");
            demo.SelectShowcaseTab(0);
        }
    }
}

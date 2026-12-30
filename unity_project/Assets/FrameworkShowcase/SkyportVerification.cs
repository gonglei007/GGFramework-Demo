#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace GGFramework.Demo
{
    public sealed partial class StartupShowcase
    {
        private async Task VerifySkyportAsync(string[] args)
        {
            Application.runInBackground = true;
            try
            {
                int index = Array.IndexOf(args, "--showcase-output");
                if (Application.isBatchMode ||
                    SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                    throw new InvalidOperationException("Skyport capture needs a visible graphical Player.");
                if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("Expected --showcase-output");
                string output = args[index + 1];
                Directory.CreateDirectory(output);
                // A hidden Player may skip the splash without ever reporting it finished.
                double deadline = Time.realtimeSinceStartupAsDouble + 8;
                while (!UnityEngine.Rendering.SplashScreen.isFinished &&
                    Time.realtimeSinceStartupAsDouble < deadline) await Awaitable.NextFrameAsync();
                Debug.Log($"Skyport ready {Screen.width}x{Screen.height}");
                for (int i = 0; i < 4; ++i) await Awaitable.NextFrameAsync();
                async Task Capture(string name)
                {
                    await Awaitable.NextFrameAsync();
                    Debug.Log("Skyport capture " + name);
                    await Awaitable.EndOfFrameAsync();
                    var image = ScreenCapture.CaptureScreenshotAsTexture();
                    try
                    {
                        float low = 1, high = 0;
                        for (int y = 0; y < image.height; y += 9)
                            for (int x = 0; x < image.width; x += 9)
                            {
                                float sample = image.GetPixel(x, y).grayscale;
                                low = Mathf.Min(low, sample);
                                high = Mathf.Max(high, sample);
                            }
                        if (high - low < .2f)
                            throw new InvalidDataException("Blank " + name + " frame. Run a visible D3D11 Player.");
                        File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
                    }
                    finally { Destroy(image); }
                }

                await Capture("departure");
                tools = true;
                await Capture("tools");
                tools = false;
                var request = new Request(Mode.Normal);
                var result = await Begin(request);
                if (result.State != GGFramework.GGClient.Startup.StartupState.Succeeded)
                    throw new InvalidOperationException("Failed to start", result.Error);
                entering = true;
                var lobby = await EnterLobbyAsync(request, result);
                await lobby.VerifyHarborAsync(Capture);
                Debug.Log("PASS Skyport handoff, route order, module return and single reward");
                Application.Quit(0);
            }
            catch (Exception error) { Debug.LogException(error); Application.Quit(1); }
        }
    }

    public partial class FrameworkShowcase
    {
        internal async Task VerifyHarborAsync(Func<string, Task> capture)
        {
            if (StartupData == null || selected != 0) throw new InvalidOperationException("Missing lobby handoff");
            await capture("harbor");
            int before = Coins;
            if (LightBeacon(1) || ClaimFlight() || !LightBeacon(0) || LightBeacon(0))
                throw new InvalidOperationException("Invalid route order");
            directory = true;
            await capture("modules");
            directory = false;
            OpenDestination(ShopTab);
            await VerifyPacking(capture);
            if (LightBeacon(1)) throw new InvalidOperationException("Hidden beacon accepted input");
            SelectShowcaseTab(0);
            if (!LightBeacon(1) || !LightBeacon(2)) throw new InvalidOperationException("Lost route on return");
            await capture("reward");
            SubscribeCoins(false);
            if (ClaimFlight()) throw new InvalidOperationException("Consumed reward without a listener");
            SubscribeCoins(true);
            if (!ClaimFlight() || ClaimFlight() || Coins != before + 1)
                throw new InvalidOperationException("Expected one coin event");
            await capture("complete");
            SelectShowcaseTab(1);
            await capture("core");
            OpenDestination(EffectsTab);
            EnsureRecipes();
            if (!Fire(effectCatalog[ShowcaseHitScope.Ring]))
                throw new InvalidOperationException("Range did not start");
            await WaitUntilReady(() => !loadingHit);
            if (lastHit?.IsPlaying != true || !hitScope.Preview) throw new InvalidOperationException(hitStatus);
            await Awaitable.WaitForSecondsAsync(.18f);
            await capture("range");
            StopHit();
            if (hitScope.Player.ActiveCount != 0 || !Fire(armed))
                throw new InvalidOperationException("Cannot replay");
            await WaitUntilReady(() => !loadingHit);
            var scope = hitScope;
            if (scope.Reads != 1 || lastHit?.IsPlaying != true || !Fire(effectCatalog["cameraShake"]) ||
                !scope.CameraMotion.IsShaking || !Fire(effectCatalog["screenVignette"]) || !scope.Overlay.IsPlaying)
                throw new InvalidOperationException("Expected replay, camera and overlay");
            SelectShowcaseTab(0);
            await WaitUntilReady(() => leavingHitScene.isDone);
            if (scope.Leases != 0 || hitScope != null || Fire(armed))
                throw new InvalidOperationException("Range outlived lobby navigation");
            Debug.Log("PASS Outfitter catalog isolation, budget, reload, range replay and scene release");
        }

        private static async Task WaitUntilReady(Func<bool> ready)
        {
            double until = Time.realtimeSinceStartupAsDouble + 15;
            while (!ready())
            {
                if (Time.realtimeSinceStartupAsDouble >= until) throw new TimeoutException("Skyport interaction");
                await Awaitable.NextFrameAsync();
            }
        }

        private async Task VerifyVoyage(Func<string, Task> capture)
        {
            EnterPack();
            if (!packOpen || CurrentPage.Name != "Inventory" || cargo.Count != 2)
                throw new InvalidOperationException("Inventory handoff");
            InspectSupply(cargo[1]);
            if (!WindowShowing || window.Parent != CurrentPage) throw new InvalidOperationException("Missing details");
            EquipSupply();
            if (equipped != cargo[1] || WindowShowing) throw new InvalidOperationException("Equip failed");
            await capture("inventory");
            InspectSupply(cargo[0]);
            await capture("details");
            LeavePack();
            if (WindowShowing || CurrentPage.Name != "Home" || packIcons.Count != 0)
                throw new InvalidOperationException("Inventory page leaked");
            OpenDestination(JourneyTab);
            async Task Arrive(string target)
            {
                var task = TravelAsync(target);
                await WaitUntilReady(() => task.IsCompleted || PendingLoad?.Paused == true);
                if (PendingLoad?.Completed != 2) throw new InvalidOperationException("Missing boarding pause");
                PendingLoad.Pause = false;
                await task;
                if (rooms.CurrentName != target || ActiveLoad.Holds != 5 || !ActiveLoad.Room.isLoaded)
                    throw new InvalidOperationException("Missing room assets");
            }
            await Arrive(SupplyStation);
            var first = ActiveLoad;
            var pending = TravelAsync(Training);
            await WaitUntilReady(() => PendingLoad?.Paused == true);
            await capture("crossing");
            CancelTravel();
            await pending;
            if (first != ActiveLoad || first.Holds != 5 || PendingLoad != null || rooms.IsSwitching)
                throw new InvalidOperationException("Canceled crossing lost committed room");
            await TravelAsync(Training,true);
            if (first != ActiveLoad || first.Holds != 5 || PendingLoad != null || !first.Room.isLoaded ||
                travelNotice != "切换失败，原场景已保留")
                throw new InvalidOperationException("Failed crossing did not roll back");
            await Arrive(Training);
            await WaitForRoomExit(first.Room);
            if (first.Holds != 0 || ShopHolds != 0 || !Shoot(0) || points != 12 || Shoot(1.1f))
                throw new InvalidOperationException("Missing equipped bonus or ownership mismatch");
            await capture("training");
            if (!Shoot(.4f) || !Shoot(.8f) || Shoot(0) || points != 25)
                throw new InvalidOperationException("Training scoring");
            OpenDestination(EffectsTab);
            await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();
            if (armed?.Id != ShowcaseHitScope.Trail) throw new InvalidOperationException("Equipment preview");
            await EndAccountAsync();
            if (equipped != null || cargo.Count != 0 || remaining != Allowance || ActiveLoad != null || shots != 0)
                throw new InvalidOperationException("Equipment or room survived account switch");
            Debug.Log("PASS Voyage inventory ownership, equipment, cancellation, rollback, scoring and session cleanup");
        }

        private async Task VerifyPacking(Func<string, Task> capture)
        {
            await WaitUntilReady(() => ShopPending == 0);
            var tonic = Catalog.Get("kit");
            if (!TryPack(tonic) || remaining != 180 || !LoadCatalog("V2"))
                throw new InvalidOperationException("First purchase");
            await WaitUntilReady(() => ShopPending == 0);
            if (TryPack(tonic) || Owned(Catalog.Get("kit")) != 0 || remaining != 180)
                throw new InvalidOperationException("Shared ID crossed catalogs");
            if (!LoadCatalog("Market")) throw new InvalidOperationException("Market unavailable");
            CancelShopBatch();
            if (TryPack(Catalog.Get("kit")) || ShopHolds != 0)
                throw new InvalidOperationException("Purchased on canceled batch");
            BindShop();
            await WaitUntilReady(() => ShopPending == 0);
            if (ShopHolds != 8 || Owned(Catalog.Get("kit")) != 1)
                throw new InvalidOperationException("Market inventory mismatch");
            await capture("shop");
            var compass = Catalog.Get("compass");
            if (!TryPack(compass) || TryPack(compass) || remaining != 30)
                throw new InvalidOperationException("Overspent local allowance");
            await VerifyVoyage(capture);
            ResetPack();
            if (remaining != Allowance || Owned(tonic) != 0) throw new InvalidOperationException("Reset failed");
        }
    }
}
#endif

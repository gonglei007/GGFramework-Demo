using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GGFramework.GGClient.Startup;
using GGFramework.GGData.Config;
using GGFramework.GGResource.Groups;
using UnityEngine;

namespace GGFramework.Demo
{
    // One group registry per attempt. Imported Resources assets never belong to the group.
    internal sealed class LobbyPreload : LimitedBatch, IDisposable
    {
        internal const string Config = "Config", Home = "NavigationHome", Inventory = "NavigationInventory",
            Shop = "Shop", Effects = "EffectRecipes";
        private const string Folder = "FrameworkShowcase", Group = "lobby-preload";
        private static readonly string[] Keys = { Config, Home, Inventory, Shop, Effects };

        [Serializable]
        private sealed class Settings
        {
            public string title = "";
            public int startingCoins = -1;
        }

        private readonly ResourceGroups groups = new((_, _, _, _) => throw new NotSupportedException());
        private readonly List<IDisposable> leases = new();
        private readonly string[] states = new string[Keys.Length];
        private readonly string missing;
        private ReleaseShop shop;
        private readonly int pauseAfter;
        internal bool HoldLateForTest;
        private bool paused;
        public bool Paused => paused && Completed >= pauseAfter;
        public int Ignored { get; private set; }
        public int Holds => leases.Count;
        public bool IsDisposed { get; private set; }
        public string Title { get; private set; }
        public ConfigTable<ShopProduct> Products { get; private set; }
        public ShowcaseEffectCatalog Recipes { get; private set; }
        public string Summary => $"{Backend} · {Completed}/{Keys.Length} · peak {Peak}/{Limit} · held {Holds}";
        public string Details => string.Join("   ", states);

        public LobbyPreload(int limit, string missing = null, int pauseAfter = -1, ReleaseShop shop = null)
            : base("大厅预加载", BatchPriority.Critical, Keys.Length, limit)
        {
            this.shop = shop;
            this.missing = missing;
            this.pauseAfter = pauseAfter;
            paused = pauseAfter >= 0;
            for (int i = 0; i < Keys.Length; i++) states[i] = Keys[i] + " waiting";
        }

        public TextAsset Borrow(string key) => IsDisposed ? null :
            groups.FindAsset(Group, ResourceTag.Other, key) as TextAsset;

        public string ShopVersion => shop?.Version ?? "V1";
        public string ShopJson => shop?.Json;

        public void Resume() => paused = false;

        public async Task RunAsync(MonoBehaviour owner, StartupContext context)
        {
            void StartRead(int index, Action<Exception> done)
            {
                if (!context.IsCurrent || IsDisposed) { done(new OperationCanceledException()); return; }
                string key = Keys[index];
                states[index] = key + " loading";
                // Keep the same dispatch and cancellation boundary without reading Resources over a verified release.
                bool fromRelease = key == Shop && shop != null && key != missing;
                string path = key == missing ? "__missing__" : key == Shop ? "Shop/V1" : key;
                var read = fromRelease ? null : Track(Resources.LoadAsync<TextAsset>(Folder + "/" + path));
                owner.StartCoroutine(Deliver(read, index, context, done));
            }

            await DispatchAsync(owner, StartRead, context.CancellationToken);
        }

        private IEnumerator Deliver(ResourceRequest read, int index, StartupContext context, Action<Exception> done)
        {
            yield return read;
            // Keep the slot until delivery. The smoke probe can deliberately release old callbacks after retry.
            while (paused && (CanDeliver || HoldLateForTest) && Completed >= pauseAfter) yield return null;
            if (!CanDeliver || IsDisposed || !context.IsCurrent)
            {
                Ignored++;
                done(new OperationCanceledException());
                yield break;
            }

            string key = Keys[index];
            Exception failure = null;
            try
            {
                string text = read == null ? shop.Json : (read.asset as TextAsset)?.text;
                Validate(key, text);
                groups.RegisterAsset(Group, ResourceTag.Other, Folder, key, new TextAsset(text) { name = key });
                leases.Add(groups.AcquireAsset(Group, ResourceTag.Other, key, _ => { }));
                states[index] = (key == Shop ? "Shop/" + Products.Current.Version : key) + " ready";
            }
            catch (Exception error)
            {
                bool required = key == Config || key == Home;
                states[index] = key + (required ? " failed" : " deferred");
                if (required) failure = new InvalidDataException("Required " + key + ": " + error.Message, error);
            }
            done(failure);
        }

        private void Validate(string key, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException("Missing " + key);
            switch (key)
            {
                case Config:
                    var settings = JsonUtility.FromJson<Settings>(text);
                    if (settings == null || string.IsNullOrWhiteSpace(settings.title) || settings.startingCoins < 0)
                        throw new InvalidDataException("Invalid lobby config.");
                    Title = settings.title;
                    break;
                case Shop:
                    if (shop != null) { Products = shop.Table; break; }
                    var table = FrameworkShowcase.CreateShopTable();
                    if (!table.TryReplace(text, out string error)) throw new InvalidDataException(error);
                    Products = table;
                    break;
                case Effects:
                    Recipes = ShowcaseEffectCatalog.Parse(text);
                    break;
            }
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            if (!HoldLateForTest) Resume();
            var cleanup = new ShowcaseCleanup();
            foreach (var lease in leases) cleanup.Run("Lobby preload handle", lease.Dispose);
            leases.Clear();
            cleanup.Run("Lobby group", groups.Dispose);
            Products = null;
            shop = null;
            Recipes = null;
            cleanup.ThrowIfFailed();
        }
    }
}

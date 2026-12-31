using System;
using System.IO;
using GGFramework.GGData.Config;
using GGFramework.GGHotUpdate;

namespace GGFramework.Demo
{
    // Only the built-in release profile promises a shop. External publishers keep their existing contract.
    internal sealed class ReleaseShop
    {
        internal readonly string Json;
        internal readonly ConfigTable<ShopProduct> Table;
        internal readonly string Version;

        private ReleaseShop(string json, ConfigTable<ShopProduct> table)
        {
            Json = json;
            Table = table;
            Version = table.Current.Version;
        }

        internal static ReleaseShop Read(ReleaseView files)
        {
            var json = File.ReadAllText(Path.Combine(files.DirectoryFor("table"), "shop.json"));
            var table = FrameworkShowcase.CreateShopTable();
            if (!table.TryReplace(json, out var error)) throw new InvalidDataException("Invalid shop: " + error);
            var version = files.GroupVersion("table");
            if (version != files.Version || version != files.GroupVersion("bundle") ||
                version != files.GroupVersion("asset") || table.Current.Version != version.ToUpperInvariant())
                throw new InvalidDataException("Shop and release versions differ");
            return new ReleaseShop(json, table);
        }

        internal bool Matches(int number) => Table.Current.Version == "V" + number &&
            Table.Current.Get("kit").Price == (number == 1 ? 20 : 65);
    }
}

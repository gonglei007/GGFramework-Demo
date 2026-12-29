using System;
using GGFramework.Core.Memory;
using GGFramework.GGData.Config;

namespace GGFramework.MemoryIntegration
{
    public static class GGDataMemory
    {
        public static MemoryAccount Config<T>(long budget, Func<ConfigSnapshot<T>> current, Func<T,long> rowBytes,
            Func<bool> idle, Action release) where T : class
            => MemoryAccount.Owned("GGData", budget, () => 0, () =>
            {
                var snapshot = current();
                if (snapshot == null) return default;
                long bytes = MemoryUsage.Text(snapshot.Version);
                foreach (var row in snapshot.Items) bytes = checked(bytes + IntPtr.Size + rowBytes(row));
                return bytes;
            }, idle, release, MemoryBasis.Payload);
    }
}

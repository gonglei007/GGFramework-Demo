using System;
using GGFramework.Core.Memory;
using GGFramework.GGUser.Channels;

namespace GGFramework.MemoryIntegration
{
    public static class GGUserMemory
    {
        public static MemoryAccount Session(long budget, Func<ChannelSdkSession> get, Func<string> serverId,
            Func<long> cachedProfile, Func<bool> idle, Action clearProfile)
            => MemoryAccount.Owned("GGUser", budget, () =>
            {
                var session = get();
                var identity = session?.Identity;
                var uid = serverId();
                long bytes = session == null ? 0 : 256 + (session.IsBusy ? 128 : 0);
                bytes += MemoryUsage.Text(identity?.UserId) + MemoryUsage.Text(identity?.Credential);
                if (!ReferenceEquals(uid, identity?.UserId)) bytes += MemoryUsage.Text(uid);
                return bytes;
            }, cachedProfile, () => get()?.IsBusy != true && idle(), clearProfile);
    }
}

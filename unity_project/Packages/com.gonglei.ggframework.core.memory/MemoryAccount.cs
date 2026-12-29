using System;

namespace GGFramework.Core.Memory
{
    public enum MemoryPressure { Normal, Warning, OverBudget, Critical }
    public enum MemoryBasis { Estimated, Declared, UnityObject, Mixed, Payload, GraphicsFormat }

    /// <summary>Exclusive resident weights. Shared assets belong to the loader only.</summary>
    public readonly struct MemoryUsage
    {
        public readonly long PinnedBytes, ReclaimableBytes;
        public long UsedBytes => PinnedBytes + ReclaimableBytes;

        public MemoryUsage(long pinned, long reclaimable = 0)
        {
            if (pinned < 0 || reclaimable < 0 || pinned > long.MaxValue - reclaimable)
                throw new ArgumentOutOfRangeException();
            PinnedBytes = pinned;
            ReclaimableBytes = reclaimable;
        }

        public static long Text(string value) => 2L * (value?.Length ?? 0);
    }

    /// <summary>One main-thread owner. Trim receives a target total, never permission to release pins.</summary>
    public sealed class MemoryAccount
    {
        public string Name { get; }
        public MemoryBasis Basis { get; }
        public long BudgetBytes { get; private set; }
        public MemoryUsage Usage { get; private set; }
        public long PeakBytes { get; private set; }
        public string Error { get; private set; }
        public long ReleasedBytes { get; private set; }
        public int TrimCount { get; private set; }
        public MemoryPressure Pressure => Usage.UsedBytes > BudgetBytes ? MemoryPressure.OverBudget :
            Usage.UsedBytes > 0 && Usage.UsedBytes >= BudgetBytes * 0.85 ? MemoryPressure.Warning : MemoryPressure.Normal;
        readonly Func<MemoryUsage> read;
        readonly Action<long> trim;

        public MemoryAccount(string name, long budget, Func<MemoryUsage> read, Action<long> trim = null,
            MemoryBasis basis = MemoryBasis.Estimated)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException(nameof(name));
            Name = name;
            Basis = basis;
            this.read = read ?? throw new ArgumentNullException(nameof(read));
            this.trim = trim;
            SetBudget(budget);
        }

        public void SetBudget(long bytes)
        {
            if (bytes < 0) throw new ArgumentOutOfRangeException(nameof(bytes));
            BudgetBytes = bytes;
        }

        public void Sample()
        {
            try
            {
                var next = read();
                if (next.ReclaimableBytes > 0 && trim == null)
                    throw new InvalidOperationException("Reclaimable bytes require a release handler.");
                Usage = next;
                PeakBytes = Math.Max(PeakBytes, Usage.UsedBytes);
                Error = null;
            }
            catch (Exception e) { Error = e.GetType().Name; }
        }

        public void ReduceTo(long target)
        {
            if (Error != null || Usage.ReclaimableBytes == 0 || Usage.UsedBytes <= target) return;
            try
            {
                var before = Usage.UsedBytes;
                trim(Math.Max(target, Usage.PinnedBytes));
                Sample();
                long freed = before - Usage.UsedBytes;
                if (freed > 0)
                {
                    TrimCount++;
                    ReleasedBytes += Math.Min(freed, long.MaxValue - ReleasedBytes);
                }
            }
            catch (Exception e) { Sample(); Error = e.GetType().Name; }
        }

        /// <summary>Combine an owner's fixed cost and an independently disposable idle scope.
        /// Re-check the ownership predicate at trim time, including after another module's callbacks.</summary>
        public static MemoryAccount Owned(string name, long budget, Func<long> fixedBytes,
            Func<long> scopeBytes, Func<bool> idle, Action release, MemoryBasis basis = MemoryBasis.Estimated)
        {
            if (idle == null || release == null) throw new ArgumentNullException();
            return new MemoryAccount(name, budget, () =>
            {
                long resident = fixedBytes();
                long scope = scopeBytes();
                if (scope < 0 || resident < 0) throw new ArgumentOutOfRangeException();
                return idle() ? new MemoryUsage(resident, scope) : new MemoryUsage(checked(resident + scope));
            }, _ => { if (idle()) release(); }, basis);
        }

        public static MemoryAccount Cache<K,V>(string name, long budget, Func<global::GGFramework.Core.BudgetedResourceCache<K,V>> get)
            => new MemoryAccount(name, budget, () =>
            {
                var cache = get();
                return cache == null ? default : new MemoryUsage(cache.PinnedBytes, cache.TotalBytes - cache.PinnedBytes);
            }, target => get()?.Trim(target), MemoryBasis.Declared);
    }
}

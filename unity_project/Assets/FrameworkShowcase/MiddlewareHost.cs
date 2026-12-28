#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Threading;
using GGFramework.GGUser.Channels;
using UnityEngine;

namespace GGFramework.Demo
{
    // Test adapter: capture completions so the driver can deliver them after a real host teardown.
    internal sealed class DeferredChannel : IChannelSdk
    {
        public int Starts, Logins, Disposals;
        public Action<bool, string> InitResult;
        public Action<ChannelIdentity, string> LoginResult;

        public void Initialize(Action<bool, string> completed)
        {
            Starts++;
            InitResult = completed;
        }

        public void Login(Action<ChannelIdentity, string> completed)
        {
            Logins++;
            LoginResult = completed;
        }

        public void Logout(Action<bool, string> completed) => throw new NotSupportedException();
        public void Pay(ChannelPaymentOrder order, Action<ChannelPaymentStatus, string> completed) =>
            throw new NotSupportedException();

        public void Dispose()
        {
            Disposals++;
            InitResult = null;
            LoginResult = null;
        }
    }

    public sealed class MiddlewareHost : MonoBehaviour
    {
        internal readonly DeferredChannel Adapter = new DeferredChannel();
        internal ChannelSdkSession Session { get; private set; }
        internal Action OnClosed;
        internal string Events = "";
        internal bool OwnerOnly = true;
        int owner;

        void Awake()
        {
            owner = Thread.CurrentThread.ManagedThreadId;
            Session = new ChannelSdkSession(Adapter);
            Session.Changed += Record;
        }

        void Record(ChannelSdkEvent e)
        {
            OwnerOnly &= Thread.CurrentThread.ManagedThreadId == owner;
            Events += (Events.Length == 0 ? "" : ",") + e.Kind;
        }

        void OnDestroy()
        {
            Session.Changed -= Record;
            Session.Dispose();
            OnClosed();
        }
    }
}
#endif

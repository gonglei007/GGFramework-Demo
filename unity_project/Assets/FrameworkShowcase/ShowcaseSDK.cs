using System;
using System.IO;
using GGFramework.GGUser.Channels;
using UnityEngine;

namespace GGFramework.Demo
{
    // A local adapter for the packaged channel lifecycle.
    public sealed class ShowcaseSDK : IChannelSdk
    {
        public bool FailNextLogin;
        public ChannelPaymentStatus NextPayment = ChannelPaymentStatus.Succeeded;
        public string UID { get; }

        public ShowcaseSDK()
        {
            string directory = Path.Combine(Application.persistentDataPath, "GGFrameworkShowcase");
            Directory.CreateDirectory(directory);
            string file = Path.Combine(directory, "demo-uid.txt");
            UID = File.Exists(file) ? File.ReadAllText(file).Trim() : "";
            if (UID.Length == 0)
            {
                UID = "demo-" + Guid.NewGuid().ToString("N").Substring(0, 12);
                File.WriteAllText(file, UID);
            }
        }

        public void Initialize(Action<bool, string> completed) => completed(true, "Offline simulator ready");

        public void Login(Action<ChannelIdentity, string> completed)
        {
            if (FailNextLogin)
            {
                FailNextLogin = false;
                completed(null, "Injected login failure; press Login to retry");
                return;
            }

            completed(new ChannelIdentity(UID), UID);
        }

        public void Logout(Action<bool, string> completed) => completed(true, "Offline logout");
        public void Pay(ChannelPaymentOrder order, Action<ChannelPaymentStatus, string> completed) =>
            completed(NextPayment, order.Id);

        public void Dispose() { }
    }
}

using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace GGFramework.Demo.Tests
{
    public class ShowcaseHttpTests
    {
        private const string Request = "POST /unavailable HTTP/1.1\r\nHost: localhost\r\nContent-Length: 2\r\nConnection: close\r\n\r\n{}";

        [TestCase(0)]  // Before the first byte
        [TestCase(34)] // Inside Host
        [TestCase(-1)] // Between the body bytes
        [TestCase(-2)] // Truncated first request, then a complete one
        public void OnlyCompletePostsReachUnavailable(int split)
        {
            // The Editor test assembly cannot reference Assembly-CSharp directly.
            var type = Type.GetType("GGFramework.Demo.ShowcaseServer, Assembly-CSharp", true);
            using var server = (IDisposable)Activator.CreateInstance(type, Application.temporaryCachePath);
            int port = new Uri((string)type.GetProperty("Address").GetValue(server)).Port;
            var count = type.GetProperty("UnavailableRequests", BindingFlags.Instance | BindingFlags.NonPublic);

            var bytes = Encoding.ASCII.GetBytes(Request);
            if (split == -2)
            {
                using var partial = Connect(port);
                partial.GetStream().Write(bytes, 0, bytes.Length - 1);
                partial.Client.Shutdown(SocketShutdown.Send);
                Assert.That(partial.GetStream().ReadByte(), Is.EqualTo(-1));
                Assert.That(count.GetValue(server), Is.EqualTo(0));
            }

            using var client = Connect(port);
            var stream = client.GetStream();
            int prefix = split == -1 ? bytes.Length - 1 : Math.Max(0, split);
            if (prefix > 0) stream.Write(bytes, 0, prefix);
            if (split != -2)
            {
                // Exceed the former 1.5 s socket timeout between request fragments.
                Assert.That(client.Client.Poll(1800000, SelectMode.SelectRead), Is.False,
                    "Fixture replied or closed before the final byte.");
            }
            stream.Write(bytes, prefix, bytes.Length - prefix);
            using var reader = new StreamReader(stream);
            string response = reader.ReadToEnd();
            StringAssert.StartsWith("HTTP/1.1 503 ", response);
            StringAssert.Contains("\"code\":503", response);
            Assert.That(count.GetValue(server), Is.EqualTo(1));
        }

        private static TcpClient Connect(int port)
        {
            var client = new TcpClient { ReceiveTimeout = 5000, SendTimeout = 5000 };
            client.Connect(IPAddress.Loopback, port);
            return client;
        }
    }
}

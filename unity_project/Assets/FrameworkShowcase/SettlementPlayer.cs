#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace GGFramework.Demo
{
    // Command-line-only test. The client stays alive across two server process deaths.
    public sealed class SettlementPlayer : MonoBehaviour
    {
        [Serializable]
        sealed class Reply
        {
            public string kind;
            public int version, balance;
        }

        [Serializable]
        sealed class Observation
        {
            public int generation, receivedVersion, receivedBalance, shownVersion;
            public string request, outcome, label;
        }

        [Serializable]
        sealed class Trace
        {
            public string run, unity;
            public List<Observation> events = new List<Observation>();
        }

        readonly Trace trace = new Trace();
        Text label;
        string folder;
        int version;
        StreamReader reader;
        StreamWriter writer;

        async void Start()
        {
            try
            {
                if (!Debug.isDebugBuild || !Application.isBatchMode)
                    throw new InvalidOperationException("Expected a batch Development Player");
                Application.runInBackground = true;
                folder = Environment.GetEnvironmentVariable("GG_SETTLEMENT_DIR");
                trace.run = Environment.GetEnvironmentVariable("GG_SETTLEMENT_RUN");
                trace.unity = Application.unityVersion;
                label = new GameObject("Fixture balance", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                label.text = "0";
                for (int epoch = 1; epoch <= 3; ++epoch)
                    await Connect(epoch);
                File.WriteAllText(Path.Combine(folder, "client.json"), JsonUtility.ToJson(trace));
                Application.Quit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                Application.Quit(1);
            }
        }

        async Task Connect(int epoch)
        {
            string endpoint = Path.Combine(folder, $"ready-{epoch}");
            var limit = DateTime.UtcNow.AddSeconds(45);
            while (!File.Exists(endpoint))
            {
                if (DateTime.UtcNow >= limit) throw new TimeoutException("Server not ready");
                await Task.Delay(40);
            }
            using var socket = new TcpClient();
            await socket.ConnectAsync(IPAddress.Loopback, int.Parse(File.ReadAllText(endpoint)));
            using var stream = socket.GetStream();
            using var input = new StreamReader(stream, Encoding.UTF8, false, 1024, true);
            using var output = new StreamWriter(stream, new UTF8Encoding(false), 1024, true)
                { AutoFlush = true, NewLine = "\n" };
            reader = input;
            writer = output;
            await Exchange(epoch, "snapshot");
            if (epoch == 1)
            {
                await Exchange(epoch, "award m1 red", true);
            }
            else if (epoch == 2)
            {
                await Exchange(epoch, "award m1 red");
                await Exchange(epoch, "award m2 blue", true);
            }
            else
            {
                await Exchange(epoch, "award m2 blue");
                await Exchange(epoch, "award m1 red"); // Original receipt, older than our snapshot.
                await Exchange(epoch, "award m2 red"); // Same key, different match.
                await Exchange(epoch, "award m3 gold");
                await Exchange(epoch, "snapshot");
            }
        }

        async Task Exchange(int epoch, string request, bool loseReceipt = false)
        {
            await writer.WriteLineAsync(request);
            string line;
            try { line = await reader.ReadLineAsync(); }
            catch (IOException) when (loseReceipt) { line = null; }
            if ((line == null) != loseReceipt) throw new IOException("Unexpected connection state");
            var reply = line == null ? new Reply { kind = "unknown", version = -1, balance = -1 }
                                     : JsonUtility.FromJson<Reply>(line);
            // Display absolute authoritative balances. Never add a delta for a replayed receipt.
            if ((reply.kind == "snapshot" || reply.kind == "applied" || reply.kind == "replay")
                && reply.version > version)
            {
                version = reply.version;
                label.text = reply.balance.ToString();
            }
            trace.events.Add(new Observation {
                generation = epoch, request = request, outcome = reply.kind,
                receivedVersion = reply.version, receivedBalance = reply.balance,
                shownVersion = version, label = label.text
            });
        }
    }
}
#endif

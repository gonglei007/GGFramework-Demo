using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace GGFramework.Demo.Tests
{
    public class LegacyZipTests
    {
        private string directory;

        [SetUp]
        public void CreateDirectory()
        {
            directory = Path.Combine(Path.GetTempPath(), "ggframework-zip-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
        }

        [TearDown]
        public void DeleteDirectory()
        {
            Directory.Delete(directory, true);
        }

        [TestCase("ExtractGZipFile", false)]
        [TestCase("FastExtractZipFile", false)]
        [TestCase("ExtractGZipFile", true)]
        [TestCase("FastExtractZipFile", true)]
        public void ExtractsArchiveAndReportsCompletionOnce(string method, bool encrypted)
        {
            string archive = encrypted ? WriteEncryptedArchive() : CreateArchive("nested/data.txt");
            string output = Path.Combine(directory, "output");
            int completions = 0;
            int progress = 0;
            Extract(method, archive, output, encrypted ? "fixture-password" : null, succeeded =>
            {
                Assert.That(succeeded, Is.True);
                completions++;
            }, (_, total) =>
            {
                Assert.That(total, Is.EqualTo(1));
                progress++;
            });

            Assert.That(completions, Is.EqualTo(1));
            Assert.That(progress, Is.EqualTo(1));
            Assert.That(File.ReadAllText(Path.Combine(output, "nested", "data.txt")), Is.EqualTo("旧资源"));
        }

        [TestCase("ExtractGZipFile")]
        [TestCase("FastExtractZipFile")]
        public void RejectsArchiveOutsideDestinationAndReportsFailureOnce(string method)
        {
            string archive = CreateArchive("../outside.txt");
            string output = Path.Combine(directory, "output");
            int completions = 0;
            LogAssert.Expect(LogType.Exception, new Regex("ZIP entry is outside the extraction directory"));
            Extract(method, archive, output, null, succeeded =>
            {
                Assert.That(succeeded, Is.False);
                completions++;
            }, null);

            Assert.That(completions, Is.EqualTo(1));
            Assert.That(File.Exists(Path.Combine(directory, "outside.txt")), Is.False);
        }

        [Test]
        public void ReadsTextProducedByThePreviousSharpZipLibCodec()
        {
            var zip = Type.GetType("ZipUtil, Assembly-CSharp", true);
            var unzip = zip.GetMethod("Unzip", new[] { typeof(string) });
            const string legacy = "H4sIAOYlGWsA/3s2ffnT3v4X69YpfJg/owEAV2utPg4AAAA=";
            Assert.That(unzip.Invoke(null, new object[] { legacy }), Is.EqualTo("旧协议 😀"));
        }

        [Test]
        public void LegacyFrameworkPrefabRetainsTheGameDebuggerComponent()
        {
            const string path = "Assets/Publish/Prefab/GGFramework.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var debugger = Type.GetType("GameDebugger, Assembly-CSharp", true);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.GetComponentInChildren(debugger, true), Is.Not.Null);
        }

#if UNITY_EDITOR_WIN
        [Test]
        public void ExistingLuaBindingsDecodeLegacyGZipAndExposeGameDebugger()
        {
            var luaType = Type.GetType("LuaInterface.LuaState, Assembly-CSharp", true);
            using (var lua = (IDisposable)Activator.CreateInstance(luaType))
            {
                Type.GetType("LuaBinder, Assembly-CSharp", true).GetMethod("Bind").Invoke(null, new object[] { lua });
                var evaluate = Array.Find(luaType.GetMethods(), method =>
                    method.Name == "DoString" && method.IsGenericMethodDefinition);
                const string script =
                    "assert(type(GameDebugger.sPushLog) == 'function'); " +
                    "assert(ZipUtil.Unzip(ZipUtil.Zip('round trip')) == 'round trip'); " +
                    "return ZipUtil.Unzip('H4sIAOYlGWsA/3s2ffnT3v4X69YpfJg/owEAV2utPg4AAAA=')";
                var result = evaluate.MakeGenericMethod(typeof(string))
                    .Invoke(lua, new object[] { script, "legacy utility binding test" });
                Assert.That(result, Is.EqualTo("旧协议 😀"));
            }
        }
#endif

        private string WriteEncryptedArchive()
        {
            const string fixture = "UEsDBBQACQAIAAAAIVBE+i0LGAAAAAkAAAAPAAAAbmVzdGVkL2RhdGEudHh0bJsV3Jee4JhEh+gLLpcLdSWMdOe1FomZUEsHCET6LQsYAAAACQAAAFBLAQIzABQACQAIAAAAIVBE+i0LGAAAAAkAAAAPAAAAAAAAAAAAAAAAAAAAAABuZXN0ZWQvZGF0YS50eHRQSwUGAAAAAAEAAQA9AAAAVQAAAAAA";
            string path = Path.Combine(directory, "encrypted.zip");
            File.WriteAllBytes(path, Convert.FromBase64String(fixture));
            return path;
        }

        private string CreateArchive(string name)
        {
            string path = Path.Combine(directory, "fixture.zip");
            using (var stream = File.Create(path))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            using (var entry = archive.CreateEntry(name).Open())
            {
                byte[] bytes = Encoding.UTF8.GetBytes("旧资源");
                entry.Write(bytes, 0, bytes.Length);
            }

            return path;
        }

        private static void Extract(string method, string archive, string output, string password,
            Action<bool> onFinish, Action<int, int> onProcess)
        {
            var type = Type.GetType("ZipUtil, Assembly-CSharp", true);
            type.GetMethod(method, BindingFlags.Public | BindingFlags.Static)
                .Invoke(null, new object[] { archive, password, output, onFinish, onProcess });
        }
    }
}

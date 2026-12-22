using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using GGFramework.GGHotUpdate;
using GGFramework.GGHotUpdate.Editor;
using GGFramework.GGLua;
using NUnit.Framework;
using UnityEngine;

namespace GGFramework.Demo.Tests
{
    public sealed class HotReleaseTests
    {
        private string root, source, output;
        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"));
            source = Path.Combine(root, "source");
            output = Path.Combine(root, "output");
            Directory.CreateDirectory(source);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(root, true);

        [TestCase("1.2.5", true)]
        [TestCase("1.3.5", false)]
        [TestCase("1.2.", false)]
        [TestCase("1.2.5.1", false)]
        [TestCase("2.0.1", true)]
        public void Compatibility(string client, bool accepted) =>
            Assert.AreEqual(accepted, new ReleaseInfo { enableClientVersions = new[] { "1.2.*", "2.0.1" } }.Accepts(client));

        [Test]
        public void LegacyListsRequireOptIn()
        {
            var list = "/table/items.txt|" + new string('a', 32);
            Assert.Throws<InvalidDataException>(() => ContentFile.Parse(list));
            var file = ContentFile.Parse(list, true).Single();
            Assert.AreEqual("table/items.txt", file.path);
            Assert.AreEqual(-1, file.length);
            Assert.AreEqual(12, ContentFile.Parse(list + "|12", true).Single().length);
        }

        [TestCase("../outside")]
        [TestCase("path//child")]
        [TestCase("path/.. /bad")]
        [TestCase("C:/windows")]
        [TestCase("nul.txt")]
        [TestCase("%2e%2e/a")]
        [TestCase("file:ads")]
        public void UnsafeNames(string name) => Assert.Throws<InvalidDataException>(() => ContentFile.SafePath(name));

        [Test]
        public void RejectsDuplicatesAndFileDirectoryConflict()
        {
            var entry = "|" + new string('a', 64) + "|1";
            Assert.Throws<InvalidDataException>(() => ContentFile.Parse("a" + entry + "\nA" + entry));
            Assert.Throws<InvalidDataException>(() => ContentFile.Parse("a" + entry + "\na/b" + entry));
        }

        [Test]
        public void BadZipCannotEscape()
        {
            string path = Path.Combine(root, "test.zip");
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
                using (var writer = new StreamWriter(zip.CreateEntry("../escape").Open())) writer.Write("escape");
            var files = new[] { new ContentFile { path = "ok", length = 6 } };
            Assert.Throws<InvalidDataException>(() => TableArchive.Extract(path, source, files, files, 10, default));
            Assert.IsFalse(File.Exists(Path.Combine(root, "escape")));
        }

        [Test]
        public void PublishDiffRollbackAndCorruptRejection()
        {
            string Publish(string version) => ReleasePublisher.Publish(new ReleaseBuild
            {
                source = source, output = output, group = "table", version = version, zip = true
            });
            File.WriteAllText(Path.Combine(source, "a"), "one");
            File.WriteAllText(Path.Combine(source, "b"), "two");
            File.WriteAllText(Path.Combine(source, "c"), "three");
            string current = Publish("v1");
            string selected = File.ReadAllText(current);
            Assert.Throws<IOException>(() => Publish("v1"));
            File.Delete(Path.Combine(source, "a"));
            File.WriteAllText(Path.Combine(source, "b"), "changed");
            Publish("v2");
            string dir = Path.Combine(output, "table", "v2");
            using (var delta = ZipFile.OpenRead(Path.Combine(dir, "delta.zip")))
                Assert.AreEqual("b", delta.Entries.Single().FullName);
            CollectionAssert.AreEqual(new[] { "a" }, File.ReadAllLines(Path.Combine(dir, "removed.txt")));
            ReleasePublisher.Rollback(output, "table", "v1");
            Assert.AreEqual(selected, File.ReadAllText(current));
            File.WriteAllText(Path.Combine(dir, "b"), "damaged");
            Assert.Throws<InvalidDataException>(() => ReleasePublisher.Rollback(output, "table", "v2"));
            Assert.AreEqual(selected, File.ReadAllText(current));
        }

        private sealed class Vm : ILuaRuntime, IDisposable
        {
            internal int Loads, Closes;
            public void Load(string path) => Loads++;
            public bool HasFunction(string name) => name == "Reward_HF.Grant";
            public object[] Call(string name, object[] args) => args;
            public void Dispose() => Closes++;
        }

        [Test]
        public void BrokenLuaKeepsLiveVmAndSuccessfulSwitchClosesIt()
        {
            var vm = new Vm();
            var bad = new Vm();
            var last = new Vm();
            using (var session = new LuaPatchSession<Vm>())
            {
                session.Activate(() => vm, p => p.AddHotfixLuaFile("Reward", "a.lua"));
                Assert.IsTrue(session.Active.HasPatch("Reward", "Grant"));
                Assert.Throws<InvalidDataException>(() => session.Activate(() => bad, p => throw new InvalidDataException()));
                Assert.AreEqual(1, bad.Closes);
                Assert.AreEqual(0, vm.Closes);
                Assert.AreEqual(7, session.Active.CallPatch("Reward", "Grant", 7, 8));
                Assert.AreEqual(1, vm.Loads);
                Assert.Throws<ArgumentException>(() => session.Active.AddHotfixLuaFile("Other", "../escape.lua"));
                session.Activate(() => last, p => p.AddHotfixLuaFile("Reward", "b.lua"));
                Assert.AreEqual(1, vm.Closes);
            }
            Assert.AreEqual(1, last.Closes);
        }
    }
}

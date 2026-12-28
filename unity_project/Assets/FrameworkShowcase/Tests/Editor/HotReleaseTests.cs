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
        [TestCase("transient", 2)]
        [TestCase("busy", 5)]
        [TestCase("mismatch", 1)]
        public void FixturePointerRequiresConfirmedSelection(string fault, int expectedAttempts)
        {
            var type = Type.GetType("GGFramework.Demo.Editor.BuildHotReleases, Assembly-CSharp-Editor", true);
            var method = type.GetMethod("SelectFixture", System.Reflection.BindingFlags.Static |
                System.Reflection.BindingFlags.NonPublic);
            var select = (Func<string, string, Action, string>)method.CreateDelegate(typeof(Func<string, string, Action, string>));
            string root = Directory.CreateDirectory(Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                string descriptor = Path.Combine(root, "v2.json");
                string current = Path.Combine(root, "current.json");
                File.WriteAllText(descriptor, "v2");
                File.WriteAllText(current, "v1");
                int attempts = 0;
                void Activate()
                {
                    attempts++;
                    if (fault == "busy" || fault == "transient" && attempts == 1)
                        throw new IOException("Pointer busy");
                    if (fault != "mismatch") File.Copy(descriptor, current, true);
                }
                if (fault == "busy") Assert.Throws<IOException>(() => select(root, descriptor, Activate));
                else if (fault == "mismatch") Assert.Throws<InvalidDataException>(() => select(root, descriptor, Activate));
                else Assert.That(select(root, descriptor, Activate), Is.EqualTo(current));
                Assert.That(attempts, Is.EqualTo(expectedAttempts));
                Assert.That(File.ReadAllText(current), Is.EqualTo(fault == "transient" ? "v2" : "v1"));
            }
            finally { Directory.Delete(root, true); }
        }

        [Test]
        public void PublisherRequiresOneVersionAcceptedByAllGroups()
        {
            var release = new ReleaseSet { groups = new[]
            {
                new ReleaseInfo { enableClientVersions = new[] { "1.2.*", "2.*.*" } },
                new ReleaseInfo { enableClientVersions = new[] { "1.3.*", "2.1.*" } },
                new ReleaseInfo { enableClientVersions = new[] { "1.*.*" } }
            }};
            Assert.Throws<InvalidDataException>(() => ReleasePublisher.ValidateCompatibility(release));
            release.groups[2].enableClientVersions = new[] { "*.*.*" };
            ReleasePublisher.ValidateCompatibility(release, "2.1.3");
            Assert.Throws<InvalidDataException>(() => ReleasePublisher.ValidateCompatibility(release, "1.2.1"));
        }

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

        // Editor scripts live in the predefined editor assembly, which asmdefs cannot reference directly.
        private static Func<string, string, Action, Action, string> FixturePublisher()
        {
            var type = Type.GetType("GGFramework.Demo.Editor.BuildHotReleases, Assembly-CSharp-Editor", true);
            var method = type.GetMethod("PublishFixture",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            return (Func<string, string, Action, Action, string>)Delegate.CreateDelegate(
                typeof(Func<string, string, Action, Action, string>), method);
        }

        [Test]
        public void FixtureResumesSelectionWithoutPublishingCommittedVersionAgain()
        {
            string descriptor = Path.Combine(root, "release.json");
            string current = Path.Combine(root, "current.json");
            int publishes = 0, selections = 0;
            string path = FixturePublisher()(root, descriptor, () =>
            {
                publishes++;
                if (publishes == 1) throw new IOException("before move");
                File.WriteAllText(descriptor, "v2");
                throw new IOException("after move");
            }, () =>
            {
                selections++;
                File.Copy(descriptor, current);
            });
            Assert.AreEqual(2, publishes);
            Assert.AreEqual(1, selections);
            Assert.AreEqual("v2", File.ReadAllText(path));
            Assert.Throws<IOException>(() => FixturePublisher()(root, descriptor,
                () => Assert.Fail("duplicate"), () => Assert.Fail("unexpected overwrite")));
        }

        [Test]
        public void FixtureRejectsMismatchedSelectionAndPermanentIOFailure()
        {
            string descriptor = Path.Combine(root, "release.json");
            int attempts = 0;
            Assert.Throws<IOException>(() => FixturePublisher()(root, descriptor,
                () => { attempts++; throw new IOException("busy"); }, () => Assert.Fail()));
            Assert.AreEqual(5, attempts);
            Assert.Throws<InvalidDataException>(() => FixturePublisher()(root, descriptor, () =>
            {
                File.WriteAllText(descriptor, "v2");
                File.WriteAllText(Path.Combine(root, "current.json"), "v1");
            }, () => Assert.Fail()));
        }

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

        [Test]
        public void SetPublisherPinsIndependentVersionsAndRefusesBrokenRollback()
        {
            void Publish(string group, string version)
            {
                File.WriteAllText(Path.Combine(source, "data"), group + version);
                ReleasePublisher.Publish(new ReleaseBuild { source = source, output = output, group = group, version = version });
            }
            Publish("table", "v1");
            Publish("bundle", "v7");
            var groups = new System.Collections.Generic.Dictionary<string, string> { ["table"] = "v1", ["bundle"] = "v7" };
            string first = ReleasePublisher.PublishSet(output, "spring", groups);
            var set = JsonUtility.FromJson<ReleaseSet>(File.ReadAllText(first));
            Assert.AreEqual("v7", set.groups.Single(g => g.group == "bundle").version);
            Assert.Throws<IOException>(() => ReleasePublisher.PublishSet(output, "spring", groups));
            Publish("table", "v2");
            groups["table"] = "v2";
            string second = ReleasePublisher.PublishSet(output, "summer", groups);
            string current = Path.Combine(output, "release-sets", "current.json");
            ReleasePublisher.RollbackSet(output, "spring");
            Assert.AreEqual(File.ReadAllText(first), File.ReadAllText(current));
            var info = JsonUtility.FromJson<ReleaseSet>(File.ReadAllText(second)).groups.Single(g => g.group == "table");
            string delta = Path.Combine(output, "table", "v2", "delta.zip");
            var original = File.ReadAllBytes(delta);
            Assert.AreEqual("v1", info.deltaFrom);
            Assert.AreEqual(original.Length, info.deltaBytes);
            Assert.AreEqual(ContentFile.Digest(delta), info.deltaSha256);
            File.WriteAllBytes(delta, new byte[original.Length]);
            Assert.Throws<InvalidDataException>(() => ReleasePublisher.RollbackSet(output, "summer"));
            Assert.AreEqual(File.ReadAllText(first), File.ReadAllText(current));
            File.WriteAllBytes(delta, original);
            File.WriteAllText(Path.Combine(output, "table", "v2", "data"), "damaged");
            Assert.Throws<InvalidDataException>(() => ReleasePublisher.RollbackSet(output, "summer"));
            Assert.AreNotEqual(File.ReadAllText(second), File.ReadAllText(current));
            Assert.AreEqual(File.ReadAllText(first), File.ReadAllText(current));
        }

        [Test]
        public void SetRejectsDuplicateAndEscapingNamesAndConcurrentOwners()
        {
            var entry = new ReleaseInfo { group = "asset", version = "v1", manifestSha256 = new string('a', 64) };
            var set = new ReleaseSet { version = "v1", groups = new[] { entry, entry } };
            Assert.Throws<InvalidDataException>(set.Validate);
            set.groups = new[] { entry };
            entry.group = "../table";
            Assert.Throws<InvalidDataException>(set.Validate);
            HotUpdateManager<Vm> Open() => new HotUpdateManager<Vm>(root, "1.2.3", new[] { "asset" },
                (_, __) => System.Threading.Tasks.Task.FromResult(new Vm()));
            using (var owner = Open())
            {
                Assert.Throws<IOException>(() => Open());
                Assert.IsNull(owner.Active);
            }
            using var next = Open();
            Assert.IsNull(next.Active);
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

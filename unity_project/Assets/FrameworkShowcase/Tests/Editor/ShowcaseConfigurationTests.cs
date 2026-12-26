using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace GGFramework.Demo.Tests
{
    public class ShowcaseConfigurationTests
    {
        private const string StartupJson = "{\"environment\":\"loopback\",\"lobbyScene\":\"Assets/Lobby.unity\"," +
            "\"updateTimeoutSeconds\":12,\"maxDownloadRetries\":0,\"allowFallback\":false}";
        private const string FlashRecipe = "{\"id\":\"flash\",\"label\":\"Flash\",\"kind\":\"flash\"," +
            "\"duration\":0.6,\"color\":\"#FF000080\"}";

        [Test]
        public void StartupAppliesConfiguredEndpointAndPolicy()
        {
            string json = StartupJson.Replace("\"loopback\"", "\"http\",\"updateBaseUrl\":\"https://example.test/updates\"");
            var settings = Parse("StartupShowcaseSettings", json);
            Assert.That(Get(settings, "UpdateEndpoint"), Is.EqualTo(new Uri("https://example.test/updates/")));
            Assert.That(Get(settings, "LobbyScene"), Is.EqualTo("Assets/Lobby.unity"));
            Assert.That(Get(settings, "UpdateTimeoutSeconds"), Is.EqualTo(12));
            Assert.That(Get(settings, "MaxDownloadRetries"), Is.EqualTo(0));
            Assert.That(Get(settings, "AllowFallback"), Is.False);
        }

        [TestCase("\"allowFallback\":false", "\"allowFallback\":false,\"maxRecoveryRetries\":-1")]
        [TestCase("\"allowFallback\":false", "\"allowFallback\":false,\"recoveryDelayMs\":10001")]
        [TestCase("\"loopback\"", "\"http\"")]
        [TestCase("\"loopback\"", "\"http\",\"updateBaseUrl\":\"file:///updates\"")]
        [TestCase("\"updateTimeoutSeconds\":12", "\"updateTimeoutSeconds\":0")]
        [TestCase("\"maxDownloadRetries\":0", "\"maxDownloadRetries\":6")]
        public void StartupRejectsInvalidSettings(string original, string replacement)
        {
            Assert.That(() => Parse("StartupShowcaseSettings", StartupJson.Replace(original, replacement)),
                Throws.TypeOf<TargetInvocationException>().With.InnerException.TypeOf<InvalidDataException>());
        }

        [Test]
        public void EffectRecipesUseConfiguredAssetAndColor()
        {
            const string prefab = "{\"id\":\"wave\",\"label\":\"Wave\",\"kind\":\"prefab\"," +
                "\"duration\":2,\"resource\":\"Effects/Wave\"}";
            var catalog = Parse("ShowcaseEffectCatalog", $"[{prefab},{FlashRecipe}]");
            var recipes = (IList)Get(catalog, "Recipes");
            Assert.That(Get(recipes[0], "Resource"), Is.EqualTo("Effects/Wave"));
            Assert.That(Get(recipes[1], "Duration"), Is.EqualTo(.6f));
            Assert.That((Color)Get(recipes[1], "Color"), Is.EqualTo((Color)new Color32(255, 0, 0, 128)));
        }

        [Test]
        public void EffectRecipesRejectDuplicatesAndInvalidValues()
        {
            foreach (string json in new[]
            {
                $"[{FlashRecipe},{FlashRecipe}]", "[null]",
                $"[{FlashRecipe.Replace("#FF000080", "invalid")}]",
                $"[{FlashRecipe.Replace("0.6", "0")}]"
            })
            {
                Assert.That(() => Parse("ShowcaseEffectCatalog", json),
                    Throws.TypeOf<TargetInvocationException>().With.InnerException.TypeOf<InvalidDataException>());
            }
        }

        [Test]
        public void SmokeWatchdogRequiresProgressAndHonorsAbsoluteDeadline()
        {
            var type = Type.GetType("GGFramework.Demo.Editor.SmokeBudget, Assembly-CSharp-Editor", true);
            var method = type.GetMethod("Expired");
            object Begin(bool startup) => Activator.CreateInstance(type, new object[] { 0d, startup, 0 });
            bool Expired(object timer, double time, int count) =>
                (bool)method.Invoke(timer, new object[] { time, count });

            var stalled = Begin(false);
            Assert.IsFalse(Expired(stalled, 99, 0));
            Assert.IsTrue(Expired(stalled, 100, 1)); // late progress cannot rescue a stalled run
            var startup = Begin(true);
            Assert.IsFalse(Expired(startup, 90, 1));
            Assert.IsTrue(Expired(startup, 100, 2));
            var active = Begin(false);
            Assert.IsFalse(Expired(active, 90, 1));
            Assert.IsFalse(Expired(active, 180, 2));
            Assert.IsFalse(Expired(active, 270, 3));
            Assert.IsTrue(Expired(active, 300, 4));
        }

        private static object Parse(string type, string json) =>
            Type.GetType("GGFramework.Demo." + type + ", Assembly-CSharp", throwOnError: true)
                .GetMethod("Parse").Invoke(null, new object[] { json });

        private static object Get(object value, string property) => value.GetType().GetProperty(property).GetValue(value);
    }
}

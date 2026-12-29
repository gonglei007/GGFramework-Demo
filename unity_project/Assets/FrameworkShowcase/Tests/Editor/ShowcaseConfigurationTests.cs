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
        [Test]
        public void RoomPrefabStaysInactiveUntilCommitAndBothDestinationsHaveResources()
        {
            const string folder = "FrameworkShowcase/";
            var prefab = Resources.Load<GameObject>(folder + "RoomPanel");
            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.activeSelf, Is.False);
            Assert.That(prefab.GetComponent<MonoBehaviour>().GetType().FullName,
                Is.EqualTo("GGFramework.Demo.RoomPanel"));
            foreach (string key in new[] { "Training", "Supply" })
                Assert.That(Resources.Load<TextAsset>(folder + key).text, Does.Contain("objective"));
            foreach (string key in new[] { "Shield", "Crystal", "Star" })
                Assert.That(Resources.Load<Texture2D>(folder + "Shop/" + key).isReadable, Is.True);
            Assert.That(Resources.Load<AudioClip>(folder + "RoomArrival").length, Is.GreaterThan(0));
        }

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

        private static object Parse(string type, string json) =>
            Type.GetType("GGFramework.Demo." + type + ", Assembly-CSharp", throwOnError: true)
                .GetMethod("Parse").Invoke(null, new object[] { json });

        private static object Get(object value, string property) => value.GetType().GetProperty(property).GetValue(value);
    }
}

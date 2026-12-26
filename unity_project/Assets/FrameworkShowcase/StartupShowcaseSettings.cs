using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace GGFramework.Demo
{
    [JsonObject(MemberSerialization.OptIn)]
    internal sealed class StartupShowcaseSettings
    {
        [JsonProperty("environment", Required = Required.Always)] public string Environment { get; private set; }
        [JsonProperty("updateBaseUrl")] private string UpdateBaseUrl { get; set; }
        [JsonProperty("lobbyScene", Required = Required.Always)] public string LobbyScene { get; private set; }
        [JsonProperty("updateTimeoutSeconds", Required = Required.Always)] public int UpdateTimeoutSeconds { get; private set; }
        [JsonProperty("maxDownloadRetries", Required = Required.Always)] public int MaxDownloadRetries { get; private set; }
        [JsonProperty("allowFallback", Required = Required.Always)] public bool AllowFallback { get; private set; }

        [JsonProperty("pauseOnBackground")] public bool PauseOnBackground { get; private set; } = true;
        [JsonProperty("maxRecoveryRetries")] public int MaxRecoveryRetries { get; private set; } = 3;
        [JsonProperty("recoveryDelayMs")] public int RecoveryDelayMs { get; private set; } = 650;

        [JsonProperty("useInstallationBucket")] public bool UseInstallationBucket { get; private set; }
        [JsonProperty("protection")] public GGFramework.GGHotUpdate.ReleaseProtection Protection { get; private set; }
        public Uri UpdateEndpoint { get; private set; }

        public static StartupShowcaseSettings Load()
        {
            var asset = Resources.Load<TextAsset>("FrameworkShowcase/StartupSettings");
            if (!asset) throw new InvalidDataException("StartupSettings.json is missing.");
            var settings = Parse(asset.text);
            if (settings.Environment == "protected" && settings.UseInstallationBucket)
            {
                var policy = settings.Protection;
                string key = $"GGHotUpdate.Bucket/{policy.channel}/{policy.platform}";
                int bucket = PlayerPrefs.GetInt(key, -1);
                if (bucket < 0 || bucket >= 100)
                {
                    bucket = new System.Random(Guid.NewGuid().GetHashCode()).Next(100);
                    PlayerPrefs.SetInt(key, bucket);
                    PlayerPrefs.Save();
                }
                policy.bucket = bucket;
            }
            return settings;
        }

        public static StartupShowcaseSettings Parse(string json)
        {
            var settings = JsonConvert.DeserializeObject<StartupShowcaseSettings>(json,
                new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error });
            if (settings == null) throw new InvalidDataException("Startup settings are empty.");
            if (string.IsNullOrWhiteSpace(settings.LobbyScene) || settings.LobbyScene == StartupShowcase.ScenePath)
                throw new InvalidDataException("Choose a lobby scene distinct from the startup scene.");
            if (settings.UpdateTimeoutSeconds < 1 || settings.UpdateTimeoutSeconds > 300 ||
                settings.MaxDownloadRetries < 0 || settings.MaxDownloadRetries > 5)
                throw new InvalidDataException("Use an update timeout of 1–300 seconds and 0–5 download retries.");

            if (settings.MaxRecoveryRetries < 0 || settings.MaxRecoveryRetries > 5 ||
                settings.RecoveryDelayMs < 0 || settings.RecoveryDelayMs > 10000)
                throw new InvalidDataException("Use 0–5 recovery retries and a delay of 0–10000 ms.");

            switch (settings.Environment)
            {
                case "loopback" when string.IsNullOrEmpty(settings.UpdateBaseUrl):
                    break;
                case "protected" when Uri.TryCreate(settings.UpdateBaseUrl, UriKind.Absolute, out var secured) &&
                    secured.Scheme == Uri.UriSchemeHttps && secured.UserInfo.Length == 0 &&
                    secured.Fragment.Length == 0 && secured.Query.Length == 0 &&
                    settings.Protection?.keys?.Length > 0:
                    GGFramework.GGHotUpdate.ReleaseSet.Identifier(settings.Protection.channel);
                    GGFramework.GGHotUpdate.ReleaseSet.Identifier(settings.Protection.platform);
                    settings.UpdateEndpoint = new Uri(secured.AbsoluteUri.TrimEnd('/') + "/release-sets/protected.json");
                    break;
                case "http" when Uri.TryCreate(settings.UpdateBaseUrl, UriKind.Absolute, out var address) &&
                    (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp) &&
                    address.UserInfo.Length == 0 && address.Query.Length == 0 && address.Fragment.Length == 0:
                    settings.UpdateEndpoint = new Uri(address.AbsoluteUri.TrimEnd('/') + "/");
                    break;
                default:
                    throw new InvalidDataException("Choose loopback, http, or protected with an HTTPS base and pinned keys.");
            }
            return settings;
        }
    }
}

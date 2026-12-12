using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace GGFramework.Demo
{
    [JsonObject(MemberSerialization.OptIn)]
    internal sealed class ShowcaseEffectRecipe
    {
        [JsonProperty("id", Required = Required.Always)] public string Id { get; private set; }
        [JsonProperty("label", Required = Required.Always)] public string Label { get; private set; }
        [JsonProperty("kind", Required = Required.Always)] public string Kind { get; private set; }
        [JsonProperty("duration", Required = Required.Always)] public float Duration { get; private set; }
        [JsonProperty("resource")] public string Resource { get; private set; }
        [JsonProperty("strength")] public float? Strength { get; private set; }
        [JsonProperty("color")] private string HtmlColor { get; set; }

        public Color Color { get; private set; }
        public bool IsPrefab => Kind == "prefab";
        public bool IsCamera => Kind == "shake" || Kind == "zoom";

        internal void Validate()
        {
            if (string.IsNullOrWhiteSpace(Id) || string.IsNullOrWhiteSpace(Label) ||
                !(Duration > 0) || float.IsInfinity(Duration))
                throw new InvalidDataException("An effect needs an ID, a label and a finite positive duration.");

            bool valid;
            if (IsPrefab)
                valid = !string.IsNullOrWhiteSpace(Resource) && !Strength.HasValue && HtmlColor == null;
            else if (IsCamera)
                valid = Resource == null && Strength is float strength && strength > 0 &&
                    !float.IsInfinity(strength) && (Kind != "zoom" || strength < 1) && HtmlColor == null;
            else
            {
                Color color = default;
                valid = (Kind == "flash" || Kind == "vignette" || Kind == "fade") &&
                    Resource == null && !Strength.HasValue && ColorUtility.TryParseHtmlString(HtmlColor, out color);
                if (valid) Color = color;
            }
            if (!valid) throw new InvalidDataException("Invalid settings for effect " + Id + " (" + Kind + ").");
        }
    }

    internal sealed class ShowcaseEffectCatalog
    {
        private readonly Dictionary<string, ShowcaseEffectRecipe> byId = new(StringComparer.Ordinal);
        public IReadOnlyList<ShowcaseEffectRecipe> Recipes { get; }
        public ShowcaseEffectRecipe this[string id] => byId[id];

        private ShowcaseEffectCatalog(ShowcaseEffectRecipe[] recipes)
        {
            if (recipes == null || recipes.Length == 0) throw new InvalidDataException("The effect catalog is empty.");
            foreach (var recipe in recipes)
            {
                if (recipe == null) throw new InvalidDataException("The effect catalog contains a null recipe.");
                recipe.Validate();
                if (!byId.TryAdd(recipe.Id, recipe)) throw new InvalidDataException("Duplicate effect ID: " + recipe.Id);
            }
            Recipes = Array.AsReadOnly(recipes);
        }

        public static ShowcaseEffectCatalog Load()
        {
            var asset = Resources.Load<TextAsset>("FrameworkShowcase/EffectRecipes");
            if (!asset) throw new InvalidDataException("EffectRecipes.json is missing.");
            return Parse(asset.text);
        }

        public static ShowcaseEffectCatalog Parse(string json) => new(
            JsonConvert.DeserializeObject<ShowcaseEffectRecipe[]>(json,
                new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error }));
    }
}

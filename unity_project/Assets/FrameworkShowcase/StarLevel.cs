using System;
using System.Collections.Generic;
using System.IO;
using GGFramework.Core.Persistence;
using GGFramework.GGData.Config;
using Newtonsoft.Json;
using UnityEngine;

namespace GGFramework.Demo
{
    internal sealed class StarLevel
    {
        [JsonProperty("id", Required = Required.Always)] public string Id { get; private set; }
        [JsonProperty("title", Required = Required.Always)] public string Title { get; private set; }
        [JsonProperty("icon", Required = Required.Always)] public string Icon { get; private set; }
        [JsonProperty("goal", Required = Required.Always)] public int Goal { get; private set; }
        [JsonProperty("seconds", Required = Required.Always)] public int Seconds { get; private set; }
        [JsonProperty("speed", Required = Required.Always)] public float Speed { get; private set; }
        [JsonProperty("radius", Required = Required.Always)] public int Radius { get; private set; }

        public static ConfigSnapshot<StarLevel> Parse(string json)
        {
            var table = new ConfigTable<StarLevel>(row => row.Id, Validate);
            if (!table.TryReplace(json, out var error)) throw new InvalidDataException(error);
            var levels = table.Current;
            if (levels.Items.Count is < 1 or > 5) throw new InvalidDataException("Expected 1–5 stages.");
            return levels;
        }

        private static string Validate(StarLevel row)
        {
            if (string.IsNullOrWhiteSpace(row.Title) || row.Title.Length > 8) return "Invalid stage title.";
            if (row.Icon is not ("Star" or "Crystal" or "Shield" or "Tonic")) return "Unknown target.";
            if (row.Goal is < 1 or > 30 || row.Seconds is < 5 or > 90 ||
                !(row.Speed >= .2f && row.Speed <= 2f) || row.Radius is < 32 or > 60)
                return "Invalid stage rules.";
            return null;
        }
    }

    // The host owns the clock. Hit testing and painting use the same design-space position.
    internal sealed class StarRound
    {
        public readonly StarLevel Level;
        public int Hits { get; private set; }
        public int Misses { get; private set; }
        public int Combo { get; private set; }
        public int Score { get; private set; }
        public float Elapsed { get; private set; }
        public float Remaining => Mathf.Max(0, Level.Seconds - Elapsed - Misses);
        public bool Won => Hits == Level.Goal;
        public bool Finished => Won || Remaining <= 0;

        public StarRound(StarLevel level) => Level = level;

        public void Advance(float seconds)
        {
            if (!Finished && seconds > 0) Elapsed += seconds;
        }

        public Vector2 Target(Rect area)
        {
            float t = Elapsed * Level.Speed + Hits * 2.4f;
            return area.center + new Vector2(Mathf.Sin(t) * (area.width / 2 - Level.Radius - 19),
                Mathf.Sin(t * 1.63f + .6f) * (area.height / 2 - Level.Radius - 19));
        }

        public bool Tap(Rect area, Vector2 point)
        {
            if (Finished || !area.Contains(point)) return false;
            float distance = Vector2.Distance(point, Target(area));
            if (distance > Level.Radius)
            {
                Combo = 0;
                Misses++;
                return false;
            }
            Hits++;
            Combo++;
            Score += 100 + Mathf.Min(Combo - 1, 5) * 10 + (distance <= Level.Radius * .45f ? 50 : 0);
            if (Won) Score += Mathf.FloorToInt(Remaining) * 10;
            return true;
        }
    }

    // Save only victories. Merge by stable level ID, never by card position.
    internal sealed class StarProgress
    {
        private readonly CompareExchangeTextFile file;
        private Dictionary<string, int> scores = new();
        public int Best(StarLevel level) => scores.TryGetValue(level.Id, out int value) ? value : 0;
        public bool Unlocked(IReadOnlyList<StarLevel> levels, int index)
        {
            if (index < 0 || index >= levels.Count) return false;
            for (int i = 0; i < index; ++i)
                if (Best(levels[i]) == 0) return false;
            return true;
        }

        public StarProgress(string path)
        {
            file = new CompareExchangeTextFile(path);
            scores = Decode(file.Read());
        }

        private static Dictionary<string, int> Decode(string text)
        {
            if (text == null) return new Dictionary<string, int>();
            var data = JsonConvert.DeserializeObject<Dictionary<string, int>>(text);
            if (data == null) throw new InvalidDataException("Invalid scores.");
            foreach (int score in data.Values)
                if (score <= 0 || score > 6900) throw new InvalidDataException("Invalid score.");
            return data;
        }

        public void Record(StarRound round)
        {
            if (!round.Won) throw new InvalidOperationException("Only completed levels can be saved.");
            for (int attempt = 0; attempt < 2; ++attempt)
            {
                string before = file.Read();
                var merged = Decode(before);
                merged.TryGetValue(round.Level.Id, out int best);
                if (best < round.Score)
                {
                    merged[round.Level.Id] = round.Score;
                    if (!file.CompareExchange(before, JsonConvert.SerializeObject(merged))) continue;
                }
                scores = merged;
                return;
            }
            throw new IOException("Progress changed during save.");
        }
    }
}

#nullable disable
using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace StarsOfDestiny.Liberation
{
    /// <summary>Seeded placement independent of Unity, runtime RNG, locale, and ordinary loot shuffle.</summary>
    public static class LiberationGenerator
    {
        public const string RulesVersion = LiberationTable.Version;
        public const string LegacyVersion = LiberationTable.Previous;
        private static readonly string[] None = new string[0];
        // FNV-1a over UTF-16LE is specified byte for byte to match the offline tool.
        private static uint Hash(string s)
        {
            uint state = 2166136261u;
            unchecked
            {
                foreach (char c in s)
                {
                    state = (state ^ (byte)c) * 16777619u;
                    state = (state ^ ((uint)c >> 8)) * 16777619u;
                }
            }
            return state;
        }
        private sealed class RandomStream
        {
            private uint x;
            public RandomStream(string seed)
            {
                x = Hash(seed);
                if (x == 0) x = 0x9e3779b9u;
            }
            public int Next(int limit)
            {
                if (limit <= 0) throw new InvalidOperationException("Empty choice.");
                x ^= x << 13; x ^= x >> 17; x ^= x << 5;
                return (int)(x % (uint)limit);
            }
        }
        // Closure never treats the game's end as a source of a key.
        private static HashSet<string> Reach(Objective[] steps, string[] initial, string[] grants, IEnumerable<string> assumed, Dictionary<string, string> placements)
        {
            var seen = new HashSet<string>(initial, StringComparer.Ordinal);
            seen.UnionWith(grants);
            seen.UnionWith(assumed);
            int prev;
            do
            {
                prev = seen.Count;
                foreach (Objective step in steps)
                {
                    if (step.Id == "hydra" || seen.Contains(step.Id) || !CampaignData.Met(seen, step.Groups)) continue;
                    seen.Add(step.Id);
                    if (placements.TryGetValue(step.Id, out string item)) seen.Add(item);
                }
            } while (prev != seen.Count);
            return seen;
        }
        public static CampaignData Create(string seed, string start = "gregminster", string flight = "earned") =>
            FromVersion(RulesVersion, seed, start, flight);

        // Reconstruct the exact bound table for existing saves. Only newly created games
        // draw from the larger pool. Never re-roll a previously visited chest on load.
        public static CampaignData FromVersion(string version, string seed, string start, string flight)
        {
            bool legacy = version == LiberationTable.Previous;
            if (!legacy && version != RulesVersion) throw new ArgumentException("Unknown Liberation rules.");
            if (seed == null) throw new ArgumentNullException(nameof(seed));
            seed = seed.Trim(' ');
            if (string.IsNullOrWhiteSpace(seed) || seed.Length > 96 || seed.Any(c => c < 32 || c == 127)) throw new ArgumentException("Use 1–96 printable characters for the seed.");
            // Reject invalid UTF-16 before passing to a serializer.
            new UTF8Encoding(false, true).GetByteCount(seed);
            if (start != "gregminster" && start != "toran") throw new ArgumentException("Unknown start.");
            if (flight != "earned" && flight != "start") throw new ArgumentException("Unknown flight policy.");
            bool quick = start == "toran";
            var initial = quick ? LiberationTable.ToranStart : None;
            var grants = quick ? LiberationTable.ToranKeys : None;
            var keyNames = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < LiberationTable.Keys.Length; i++) keyNames.Add(LiberationTable.Keys[i], LiberationTable.Names[i]);
            var pool = LiberationTable.Keys.Where(k => !grants.Contains(k)).ToArray();
            var chests = legacy ? LiberationTable.Chests : LiberationTable.Chests.Concat(LiberationTable.MoreChests).ToArray();
            var steps = legacy ? LiberationTable.Steps.Select(PreviousStep).ToArray()
                : LiberationTable.Steps.Concat(LiberationTable.MoreSteps).ToArray();
            var gates = legacy ? LiberationTable.Gates.Where(g => g.Id != "cargo").ToArray() : LiberationTable.Gates;
            var candidates = chests.Where(c => !quick || c.AssetName != "vb5").Select(c => c.ObjectiveId).ToArray();
            var random = new RandomStream(version + "|" + start + "|" + seed);
            var mapping = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = pool.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                string tmp = pool[i]; pool[i] = pool[j]; pool[j] = tmp;
            }
            // Reserve one early chest for Kwaba before a lucky
            // cluster of optional keys can exhaust the entire starting territory.
            if (!quick)
            {
                int at = Array.IndexOf(pool, "key.earring");
                pool[at] = pool[0]; pool[0] = "key.earring";
            }
            // Assume only unplaced keys OTHER than the one being placed. Then
            // include any already-placed keys actually recoverable from that state.
            for (int i = 0; i < pool.Length; i++)
            {
                var canReach = Reach(steps, initial, grants, pool.Skip(i + 1), mapping);
                var allowed = candidates.Where(c => !mapping.ContainsKey(c) && canReach.Contains(c)).ToArray();
                if (allowed.Length == 0) throw new InvalidOperationException("No legal location for " + pool[i]);
                mapping.Add(allowed[random.Next(allowed.Length)], pool[i]);
            }
            var forward = Reach(steps, initial, grants, None, mapping);
            if (keyNames.Keys.Any(k => !forward.Contains(k)) || !steps.All(s => s.Id == "hydra" ? CampaignData.Met(forward, s.Groups) : forward.Contains(s.Id)))
                throw new InvalidOperationException("Cannot reach all keys, story objectives and finale.");
            var subjects = chests.Where(c => mapping.ContainsKey(c.ObjectiveId)).Select(c => c.ObjectiveId + "=" + mapping[c.ObjectiveId]);
            string code = version + "|" + start + "|" + flight + "|" + seed + "|" + string.Join(",", subjects);
            string fp = version + "-" + Hash(code).ToString("x8", CultureInfo.InvariantCulture) + "-" + Hash("#" + code).ToString("x8", CultureInfo.InvariantCulture);
            return new CampaignData(steps, gates, chests, keyNames, initial, grants, mapping, seed, start, flight, fp);
        }

        private static Objective PreviousStep(Objective step)
        {
            string[][] groups;
            switch (step.Id)
            {
                case "spears": groups = new[] { new[] { "plans" }, new[] { "engine" }, new[] { "key.spear" } }; break;
                case "chest_kalekka_east": groups = new[] { new[] { "engine" } }; break;
                default: return step;
            }
            return new Objective(step.Id, step.Title, step.Where, step.Kind, groups, step.Optional);
        }
    }
}

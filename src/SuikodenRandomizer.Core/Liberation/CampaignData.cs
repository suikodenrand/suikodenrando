#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Security.Cryptography;

namespace StarsOfDestiny.Liberation
{
    // Tables are immutable after construction. A plugin cannot silently change the live
    // requirements or placements through a reference it kept from the seed generator.
    public sealed class Objective
    {
        public string Id { get; }
        public string Title { get; }
        public string Where { get; }
        public string Kind { get; }
        public bool Optional { get; }
        internal readonly string[][] Groups;
        public string[][] Requires { get { return Copy(Groups); } }
        public bool IsEncounter { get { return Kind == "Boss" || Kind == "Duel" || Kind == "Final boss"; } }
        internal static string[][] Copy(string[][] groups)
        {
            return groups.Select(g => g.ToArray()).ToArray();
        }

        public Objective(string id, string title, string where, string kind, string[][] requires, bool optional)
        {
            Id = id; Title = title; Where = where; Kind = kind; Groups = Copy(requires); Optional = optional;
        }
    }

    public sealed class Gate
    {
        public string Id { get; }
        public string Name { get; }
        public string Hint { get; }
        internal readonly string[][] Groups;
        public string[][] Requires { get { return Objective.Copy(Groups); } }
        public Gate(string id, string name, string hint, string[][] requires)
        {
            Id = id; Name = name; Hint = hint; Groups = Objective.Copy(requires);
        }
    }

    public sealed class Chest
    {
        public string ObjectiveId { get; }
        public string AssetName { get; }
        // Index into the asset's map event table, which can differ from the live map number.
        public int MapIndex { get; }
        public int EventIndex { get; }
        public int ItemId { get; }
        public string CommandSha256 { get; }
        // Build an observed record before any ordinary item replacements. Include the
        // complete eventCom data including padding. The seed supplies the objective ID.
        public static Chest FromOriginal(string assetName, int mapIndex, int eventIndex, int itemId, byte[] eventCom)
        {
            if (eventCom == null || eventCom.Length == 0) throw new ArgumentException("Missing original commands.");
            using (var sha = SHA256.Create())
            {
                string digest = BitConverter.ToString(sha.ComputeHash(eventCom)).Replace("-", "").ToLowerInvariant();
                return new Chest(null, assetName, mapIndex, eventIndex, itemId, digest);
            }
        }

        public Chest(string objectiveId, string assetName, int mapIndex, int eventIndex, int itemId, string commandSha256)
        {
            ObjectiveId = objectiveId; AssetName = assetName; MapIndex = mapIndex;
            EventIndex = eventIndex; ItemId = itemId; CommandSha256 = commandSha256;
        }
    }

    public sealed class CampaignData
    {
        internal readonly Objective[] Steps;
        internal readonly Gate[] Doors;
        internal readonly Chest[] Locations;
        internal readonly string[] InitialSteps;
        internal readonly string[] InitialKeys;
        internal readonly Dictionary<string, Objective> ById;
        internal readonly Dictionary<string, Gate> GatesById;
        internal readonly Dictionary<(string, int, int), Chest> ByEvent;
        public Objective[] Objectives { get { return Steps.ToArray(); } }
        public Gate[] Gates { get { return Doors.ToArray(); } }
        public Chest[] Chests { get { return Locations.ToArray(); } }
        public string[] StartingObjectives { get { return InitialSteps.ToArray(); } }
        public string[] StartingKeys { get { return InitialKeys.ToArray(); } }
        public IReadOnlyDictionary<string, string> KeyNames { get; }
        public IReadOnlyDictionary<string, string> Placements { get; }
        public string Seed { get; }
        public string Start { get; }
        public string Flight { get; }
        public string Fingerprint { get; }
        public string RulesVersion => Fingerprint.StartsWith(LiberationTable.Previous + "-", StringComparison.Ordinal)
            ? LiberationTable.Previous : LiberationTable.Version;

        public CampaignData(Objective[] objectives, Gate[] gates, Chest[] chests,
            Dictionary<string, string> keyNames, string[] startingObjectives, string[] startingKeys,
            Dictionary<string, string> placements, string seed, string start, string flight, string fingerprint)
        {
            Steps = objectives.ToArray(); Doors = gates.ToArray(); Locations = chests.ToArray();
            ById = Steps.ToDictionary(n => n.Id, StringComparer.Ordinal);
            GatesById = Doors.ToDictionary(g => g.Id, StringComparer.Ordinal);
            ByEvent = Locations.ToDictionary(c => (c.AssetName, c.MapIndex, c.EventIndex));
            InitialSteps = startingObjectives.ToArray(); InitialKeys = startingKeys.ToArray();
            KeyNames = Freeze(keyNames); Placements = Freeze(placements);
            Seed = seed; Start = start; Flight = flight; Fingerprint = fingerprint;
            Validate();
        }

        private static ReadOnlyDictionary<string, string> Freeze(Dictionary<string, string> input)
        {
            return new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(input, StringComparer.Ordinal));
        }

        internal static bool Met(HashSet<string> flags, string[][] groups)
        {
            foreach (string[] group in groups)
            {
                bool ok = false;
                foreach (string token in group) if (flags.Contains(token)) { ok = true; break; }
                if (!ok) return false;
            }
            return true;
        }

        // Preflight every selected source before permitting a new run or loading its save.
        // The input must come from the installed event data, not the generation tables.
        public Decision InspectSources(IEnumerable<Chest> originals)
        {
            if (originals == null) throw new ArgumentNullException(nameof(originals));
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (Chest observed in originals)
            {
                if (observed == null) return new Decision(Status.Incompatible, "Missing original chest data.");
                if (!ByEvent.TryGetValue((observed.AssetName, observed.MapIndex, observed.EventIndex), out Chest expected) ||
                    !Placements.ContainsKey(expected.ObjectiveId)) continue;
                if (!seen.Add(expected.ObjectiveId) || expected.ItemId != observed.ItemId ||
                    !string.Equals(observed.CommandSha256, expected.CommandSha256, StringComparison.OrdinalIgnoreCase))
                    return new Decision(Status.Incompatible, "Duplicate or changed chest event.", expected.ObjectiveId);
            }
            foreach (string id in Placements.Keys)
                if (!seen.Contains(id)) return new Decision(Status.Incompatible, "Missing chest event.", id);
            return new Decision(Status.Ready);
        }

        private void Validate()
        {
            if (string.IsNullOrWhiteSpace(Seed) || string.IsNullOrWhiteSpace(Fingerprint) ||
                (Start != "gregminster" && Start != "toran") || (Flight != "start" && Flight != "earned"))
                throw new ArgumentException("Invalid seed, fingerprint or campaign settings.");
            if (Steps.Length > ushort.MaxValue || !ById.ContainsKey("hydra") ||
                ById["hydra"].Kind != "Final boss" || !ById.ContainsKey("alliance") ||
                !ById.ContainsKey("paintings") || ById["paintings"].Kind != "Puzzle")
                throw new ArgumentException("Campaign objectives do not match the supported rules.");
            if (KeyNames.Any(kv => !kv.Key.StartsWith("key.", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(kv.Value)) ||
                Steps.Any(n => string.IsNullOrWhiteSpace(n.Id) || n.Id.StartsWith("key.", StringComparison.Ordinal)))
                throw new ArgumentException("Invalid key or objective identifier.");
            var chestIds = new HashSet<string>(Locations.Select(c => c.ObjectiveId), StringComparer.Ordinal);
            if (chestIds.Count != Locations.Length || !chestIds.SetEquals(Steps.Where(s => s.Kind == "Chest").Select(s => s.Id)) ||
                Locations.Any(c => string.IsNullOrWhiteSpace(c.AssetName) || c.MapIndex < 0 || c.EventIndex < 0 ||
                    c.ItemId < 0 || c.CommandSha256 == null || c.CommandSha256.Length != 64 ||
                    !c.CommandSha256.All(Uri.IsHexDigit)) || Placements.Keys.Any(id => !chestIds.Contains(id)))
                throw new ArgumentException("Invalid or duplicated chest mapping.");
            string[] assigned = InitialKeys.Concat(Placements.Values).ToArray();
            if (assigned.Length != KeyNames.Count || !new HashSet<string>(assigned).SetEquals(KeyNames.Keys))
                throw new ArgumentException("Every campaign key must have exactly one source.");
            foreach (string[] group in Steps.SelectMany(n => n.Groups).Concat(Doors.SelectMany(g => g.Groups)))
                if (group.Length == 0 || group.Any(k => !(ById.ContainsKey(k) || KeyNames.ContainsKey(k))))
                    throw new ArgumentException("A prerequisite has no valid source.");
            var initial = new HashSet<string>(InitialSteps.Concat(InitialKeys), StringComparer.Ordinal);
            if ((Start == "gregminster" && initial.Count != 0) ||
                (Start == "toran" && (!new HashSet<string>(InitialSteps).SetEquals(LiberationTable.ToranStart) ||
                    !new HashSet<string>(InitialKeys).SetEquals(LiberationTable.ToranKeys) ||
                    Locations.Any(ch => ch.AssetName == "vb5" && Placements.ContainsKey(ch.ObjectiveId)))) ||
                initial.Count != InitialSteps.Length + InitialKeys.Length ||
                InitialSteps.Any(id => !ById.ContainsKey(id) || chestIds.Contains(id) || !Met(initial, ById[id].Groups)) ||
                initial.Contains("hydra"))
                throw new ArgumentException("Invalid starting state.");
            // Independent monotone closure rejects circular placements even with valid-looking metadata.
            int before;
            do
            {
                before = initial.Count;
                foreach (Objective n in Steps)
                {
                    if (n.Id == "hydra" || initial.Contains(n.Id) || (n.Kind == "Chest" && !Placements.ContainsKey(n.Id)) ||
                        !Met(initial, n.Groups)) continue;
                    initial.Add(n.Id);
                    if (Placements.TryGetValue(n.Id, out string key)) initial.Add(key);
                }
            } while (initial.Count != before);
            if (!Met(initial, ById["hydra"].Groups) || KeyNames.Keys.Any(k => !initial.Contains(k)) ||
                Steps.Any(n => !n.Optional && n.Id != "hydra" && !initial.Contains(n.Id)))
                throw new ArgumentException("Unreachable campaign objective or key.");
        }
    }
}

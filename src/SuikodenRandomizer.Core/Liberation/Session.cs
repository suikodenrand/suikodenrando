#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;

namespace StarsOfDestiny.Liberation
{
    public enum Outcome { Cancelled, Success, Victory, Defeat, Escape, InventoryFull }
    public enum Status { Unknown, Native, Incompatible, Locked, Claimed, Busy, Ended, Rejected, Ready, Applied }

    public sealed class Decision
    {
        public Status Status { get; }
        public string Message { get; }
        public string ObjectiveId { get; }
        // This is populated on commit only, so inspections cannot accidentally give an item.
        public string AwardedKey { get; }
        public bool Allowed { get { return Status == Status.Ready || Status == Status.Native || Status == Status.Applied; } }
        public bool Changed { get { return Status == Status.Applied; } }

        internal Decision(Status status, string message = "", string objectiveId = null, string awardedKey = null)
        {
            Status = status; Message = message; ObjectiveId = objectiveId; AwardedKey = awardedKey;
        }
    }

    // A reference-identity ticket ties each callback to the exact event that started it.
    public sealed class Ticket
    {
        public string ObjectiveId { get; }
        internal Ticket(string id) { ObjectiveId = id; }
    }

    // Use one instance on the game thread for the currently loaded Liberation campaign.
    // Calls are synchronous. The host owns all UI, event interception and native save I/O.
    public sealed partial class Session
    {
        public const string Mode = "s1.openworld.liberation.keys";
        public CampaignData Data { get; }
        public string CampaignId { get; }
        private HashSet<string> flags;
        private List<string> history = new List<string>();
        private Ticket pending;
        private static readonly int[] Gallery = { 3, 2, 4, 1 };

        public Session(CampaignData data, string campaignId) : this(data, campaignId, false) { }

        public Session(CampaignData data, string campaignId, bool pannuEnabled)
        {
            PannuEnabled = pannuEnabled;
            Data = data ?? throw new ArgumentNullException(nameof(data));
            if (string.IsNullOrWhiteSpace(campaignId)) throw new ArgumentException("A campaign ID is required.", nameof(campaignId));
            CampaignId = campaignId;
            flags = new HashSet<string>(data.InitialSteps.Concat(data.InitialKeys), StringComparer.Ordinal);
        }

        public bool Has(string token) { return flags.Contains(token); }
        public bool Won { get { return Has("hydra"); } }
        public bool AirshipAvailable { get { return Data.Flight == "start" || Has("alliance"); } }
        private PannuBattle pannu;
        public bool PannuEnabled { get; private set; }
        public bool PannuCleared { get; private set; }
        public bool NeedsPannu => PannuEnabled && !PannuCleared && Has("cannon") && !Has("dragon") && !Pending && !Won;
        public bool Pending { get { return pending != null || pannu != null; } }

        public PannuBattle BeginPannu(IEnumerable<int> identities)
        {
            if (!NeedsPannu) return null;
            return pannu = new PannuBattle(Data.Seed, identities);
        }

        public bool FinishPannu(PannuBattle battle, bool accept)
        {
            if (pannu == null || !ReferenceEquals(pannu, battle)) return false;
            pannu = null;
            if (!accept || battle.State != BattleState.Victory) return false;
            PannuCleared = true;
            return true;
        }
        public string[] History { get { return history.ToArray(); } }
        public string[] Keys { get { return Data.KeyNames.Keys.Where(Has).OrderBy(k => k, StringComparer.Ordinal).ToArray(); } }

        private string Label(string token)
        {
            return Data.KeyNames.TryGetValue(token, out string name) ? name : Data.ById[token].Title;
        }
        private string Missing(string[][] groups)
        {
            return string.Join(" and ", groups.Where(g => !g.Any(Has)).Select(g =>
                g.Length == 1 ? Label(g[0]) : "(" + string.Join(" or ", g.Select(Label)) + ")"));
        }

        public Decision CheckGate(string gateId)
        {
            if (gateId == null || !Data.GatesById.TryGetValue(gateId, out Gate gate))
                return new Decision(Status.Unknown, "Unknown Liberation gate.");
            if (CampaignData.Met(flags, gate.Groups)) return new Decision(Status.Ready);
            return new Decision(Status.Locked, string.IsNullOrWhiteSpace(gate.Hint) ? Missing(gate.Groups) : gate.Hint);
        }

        // Call only when a story change would permanently remove candidate locations.
        // A reversible departure or normal map transition should remain unrestricted.
        public Decision CheckPermanentClosure(IEnumerable<string> disappearingChests)
        {
            if (disappearingChests == null) throw new ArgumentNullException(nameof(disappearingChests));
            if (Pending) return new Decision(Status.Busy, "Wait for the active interaction to finish.");
            foreach (string id in disappearingChests)
            {
                if (id == null || !Data.ById.TryGetValue(id, out Objective step) || step.Kind != "Chest")
                    return new Decision(Status.Unknown, "Unknown disappearing chest.");
                if (!Won && Data.Placements.TryGetValue(id, out string key) && !Has(key))
                    return new Decision(Status.Locked, "There is still a key item in " + step.Where + ".", id);
            }
            return new Decision(Status.Ready);
        }

        public Decision CheckObjective(string id)
        {
            if (id == null || !Data.ById.TryGetValue(id, out Objective n))
                return new Decision(Status.Unknown, "Unknown Liberation objective.");
            if (n.Kind == "Chest" && !Data.Placements.ContainsKey(id)) return new Decision(Status.Native);
            if (id == "dragon" && PannuEnabled && !PannuCleared && Has("cannon") && !Pending)
                return new Decision(Status.Locked, "Win the battle at Pannu Yakuta first.", id);
            if (Has(id)) return new Decision(Status.Claimed, "Already completed.", id);
            if (Won) return new Decision(Status.Ended, "The campaign has ended.", id);
            if (Pending) return new Decision(Status.Busy, "Another interaction is in progress.", id);
            if (!CampaignData.Met(flags, n.Groups)) return new Decision(Status.Locked, Missing(n.Groups), id);
            return new Decision(Status.Ready, "", id);
        }

        public bool IsAvailable(string id) { return CheckObjective(id).Status == Status.Ready; }
        public Objective[] Available() { return Data.Steps.Where(n => IsAvailable(n.Id)).ToArray(); }

        // Only story, interaction and puzzle objectives use this direct entry point.
        public Decision Complete(string id, Outcome outcome, params int[] paintings)
        {
            Decision check = CheckObjective(id);
            if (check.Status != Status.Ready) return check;
            Objective n = Data.ById[id];
            if (n.Kind == "Chest" || n.IsEncounter || outcome != Outcome.Success)
                return new Decision(Status.Rejected, "Requires the matching successful interaction.", id);
            if (id == "paintings" && (paintings == null || !Gallery.SequenceEqual(paintings)))
                return new Decision(Status.Rejected, "The passage stays shut.", id);
            return Commit(id);
        }

        // Bind to the encounter slot rather than the enemy chosen by a boss shuffle.
        public Ticket BeginEncounter(string id)
        {
            if (!IsAvailable(id) || !Data.ById[id].IsEncounter) return null;
            return pending = new Ticket(id);
        }

        public Decision FinishEncounter(Ticket ticket, Outcome outcome)
        {
            return Finish(ticket, false, outcome == Outcome.Victory);
        }

        // Supply the original event table index, item ID and SHA-256 of the original command
        // byte array captured before any ordinary loot or chest edits.
        public Decision InspectChest(string assetName, int mapIndex, int eventIndex, int itemId, string commandSha256)
        {
            if (!Data.ByEvent.TryGetValue((assetName, mapIndex, eventIndex), out Chest chest) ||
                !Data.Placements.ContainsKey(chest.ObjectiveId)) return new Decision(Status.Native);
            if (itemId != chest.ItemId || !string.Equals(commandSha256, chest.CommandSha256, StringComparison.OrdinalIgnoreCase))
                return new Decision(Status.Incompatible, "Chest data differs from this seed. Leave the chest unopened.", chest.ObjectiveId);
            return CheckObjective(chest.ObjectiveId);
        }

        public Ticket BeginChest(string assetName, int mapIndex, int eventIndex, int itemId, string commandSha256)
        {
            Decision check = InspectChest(assetName, mapIndex, eventIndex, itemId, commandSha256);
            if (check.Status != Status.Ready) return null;
            return pending = new Ticket(check.ObjectiveId);
        }

        // The host may keep the ordinary loot. Only a confirmed successful open awards the
        // separate campaign key. A full inventory, failed delivery or cancellation can retry.
        public Decision FinishChest(Ticket ticket, Outcome outcome)
        {
            return Finish(ticket, true, outcome == Outcome.Success);
        }

        private Decision Finish(Ticket ticket, bool isChest, bool success)
        {
            if (ticket == null || !ReferenceEquals(ticket, pending) ||
                (Data.ById[ticket.ObjectiveId].Kind == "Chest") != isChest)
                return new Decision(Status.Rejected, "Unmatched or stale result.");
            pending = null;
            if (!success) return new Decision(Status.Rejected, "No progress recorded.", ticket.ObjectiveId);
            return Commit(ticket.ObjectiveId);
        }

        // Call on a scene abort if the normal end callback cannot run.
        public void CancelPending() { pending = null; pannu = null; }

        private Decision Commit(string id)
        {
            Decision check = CheckObjective(id);
            if (check.Status != Status.Ready) return check;
            flags.Add(id);
            history.Add(id);
            if (Data.Placements.TryGetValue(id, out string key))
            {
                flags.Add(key);
                return new Decision(Status.Applied, Data.KeyNames[key], id, key);
            }
            return new Decision(Status.Applied, Data.ById[id].Title, id);
        }
    }
}

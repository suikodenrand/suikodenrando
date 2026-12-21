using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using StarsOfDestiny.Launcher.Core;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Suikoden2;
using SuikodenRandomizer.Core.Treasure;

namespace SaveBindingEditor.Core;

// A native checkpoint already owns the player’s gear. Build first-join history
// from this checkpoint so the next load cannot replace an active party’s items.
internal static class RebuildProgress
{
    internal static HashSet<int> UnusedRoles(NativeSaveDocument save, ShuffleSpoilerInput input)
    {
        using var doc = JsonDocument.Parse(save.Json);
        var root = doc.RootElement;
        bool first = input.Game == 1;
        // Require an unused membership record as well as untouched progression.
        // A missing or short flag bank is never permission to reset sharpening.
        if (!root.TryGetProperty(first ? "member_flag" : "chara_flag", out var flags) ||
            flags.ValueKind != JsonValueKind.Array) return [];
        var present = Party(root, first);
        var bases = first
            ? root.GetProperty("player_base").EnumerateArray().ToDictionary(x => x.GetProperty("chara_no").GetInt32())
            : root.GetProperty("chara_data").GetProperty("c_varia_dat").EnumerateArray()
                .Select((row, index) => (row, index)).ToDictionary(x => x.index, x => x.row);
        return input.Profile.RoleIds.Where(role => !BindingDocument.KeepsCanonical(input.Profile, role) &&
            !present.Contains(role) && role < flags.GetArrayLength() && flags[role].GetByte() == 0 &&
            bases.TryGetValue(role, out var row) && row.GetProperty("level").GetInt32() == 1 &&
            row.GetProperty("exp").GetInt32() == 0).ToHashSet();
    }

    internal static void First(NativeSaveDocument save, ShuffleSpoilerInput input,
        JsonObject weapon, JsonObject gear, JsonObject treasure)
    {
        using var doc = JsonDocument.Parse(save.Json);
        var root = doc.RootElement;
        var flags = root.GetProperty("member_flag").EnumerateArray().Select(x => x.GetByte()).ToArray();
        var party = Party(root, true);
        var previous = input.Profile.RoleIds.Where(role => !BindingDocument.KeepsCanonical(input.Profile, role))
            .OrderBy(id => id).ToArray();
        var bases = root.GetProperty("player_base").EnumerateArray().ToDictionary(x => x.GetProperty("chara_no").GetInt32());
        var joined = previous.Where(role => party.Contains(role) || role < flags.Length && (flags[role] & 3) != 0 ||
            bases[role].GetProperty("level").GetInt32() > 1 || bases[role].GetProperty("exp").GetInt32() != 0).ToArray();
        weapon["policy"] = input.WeaponPolicy;
        if (input.WeaponPolicy == "TirVariance") weapon["initializedRoles"] = BindingJson.Array(joined);
        gear["policy"] = input.EquipmentPolicy;
        if (input.EquipmentPolicy == "MatchRole")
        {
            var inventories = new JsonArray();
            foreach (int role in previous)
            {
                var row = bases[role];
                var items = row.GetProperty("item").EnumerateArray().Select(item => new
                {
                    id = item.GetProperty("item_id").GetUInt16(),
                    equipped = item.GetProperty("soubi").GetByte(),
                    data = item.GetProperty("data").GetByte()
                }).ToArray();
                inventories.Add(JsonSerializer.SerializeToNode(new { role, count = row.GetProperty("item_kazu").GetByte(), items }));
            }
            gear["initializedRoles"] = BindingJson.Array(joined);
            gear["canonicalRoleInventories"] = inventories;
        }
        if (input.ShuffleChests == true)
        {
            treasure["enabled"] = true;
            BindingDocument.WriteTreasure(treasure, TreasureShuffleProfile.Create(input.Profile.Seed));
        }
    }

    internal static void Second(NativeSaveDocument save, ShuffleSpoilerInput input, JsonObject main)
    {
        using var doc = JsonDocument.Parse(save.Json);
        var root = doc.RootElement;
        var party = Party(root, false);
        var rows = root.GetProperty("chara_data").GetProperty("c_varia_dat");
        bool hasFlags = root.TryGetProperty("chara_flag", out var flags) && flags.ValueKind == JsonValueKind.Array;
        var eligible = input.Profile.Assignments.Where(p => !BindingDocument.KeepsCanonical(input.Profile, p.Key)).ToArray();
        // Progress on a bench character must survive the next party change.
        var joined = eligible.Where(pair => party.Contains(pair.Key) ||
            hasFlags && pair.Key < flags.GetArrayLength() && flags[pair.Key].GetByte() != 0 ||
            rows[pair.Key].GetProperty("level").GetInt32() > 1 || rows[pair.Key].GetProperty("exp").GetInt32() != 0)
            .Select(pair => pair.Value).Order().ToArray();
        main["IncludeProtagonist"] = input.Profile.IncludesProtagonist;
        main["JoiningWeaponLevel"] = input.WeaponPolicy;
        main["JoiningEquipment"] = input.EquipmentPolicy;
        if (input.WeaponPolicy != "Donor")
            main["JoiningWeaponInitializedDonors"] = BindingJson.Array(input.WeaponPolicy == "RiouVariance" ? joined :
                eligible.Select(pair => pair.Value).Order());
        if (input.EquipmentPolicy != "MatchRole") return;
        var loadouts = new JsonObject();
        foreach (int role in input.Profile.RoleIds)
        {
            var row = rows[role];
            static byte[] Triplet(JsonElement values, string? key)
            {
                if (values.ValueKind != JsonValueKind.Array || values.GetArrayLength() != 3)
                    throw new InvalidDataException("The Suikoden II save needs all three equipment slots for each role.");
                return values.EnumerateArray().Select(x => (key == null ? x : x.GetProperty(key)).GetByte()).ToArray();
            }
            var items = row.GetProperty("item_eqp");
            loadouts[role.ToString(CultureInfo.InvariantCulture)] = JsonSerializer.SerializeToNode(new
            {
                Armor = Triplet(row.GetProperty("bogu_eqp"), null),
                Items = Triplet(items, "item_no"),
                ItemUses = Triplet(items, "use_cnt")
            });
        }
        main["JoiningEquipmentInitializedDonors"] = BindingJson.Array(joined);
        main["OriginalRoleEquipment"] = loadouts;
    }

    private static HashSet<int> Party(JsonElement root, bool first)
    {
        var party = root.GetProperty("party_data");
        int[] codes = party.GetProperty(first ? "chara_code" : "party_cha_no").EnumerateArray()
            .Take(first ? 6 : 8).Select(c => c.GetInt32()).ToArray();
        if (!first) return codes.Where(Gsd2CharacterCatalog.IsNormalCombat).ToHashSet();
        var order = party.GetProperty("narabi").EnumerateArray().Take(6).Select(c => c.GetInt32()).ToArray();
        return AvatarPartyLayout.GetActiveResidentSlots(codes, order, party.GetProperty("player_kazu").GetInt32())
            .Select(i => codes[i]).Where(CombatCatalog.IsNormalCombat).ToHashSet();
    }

    internal static byte[] StartingRoster(NativeSaveDocument save, string fingerprint)
    {
        using var doc = JsonDocument.Parse(save.Json);
        bool first = save.Game == BindingGame.SuikodenI;
        var roles = Party(doc.RootElement, first);
        roles.Add(first ? CombatCatalog.TirId : Gsd2CharacterCatalog.ProtagonistId);
        string version = first ? "open-world-party-v1" : "gsd2-story-party-v1";
        string ids = string.Join(",", roles.Order().Select(id => id.ToString(CultureInfo.InvariantCulture)));
        return Encoding.UTF8.GetBytes($"{version}\n{fingerprint}\n{ids}\n\n");
    }
}

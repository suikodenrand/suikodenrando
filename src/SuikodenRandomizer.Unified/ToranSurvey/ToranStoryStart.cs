extern alias GSD1;

using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core;

namespace SuikodenRandomizer.AvatarPlugin;

// New Game only. Loading uses the native saved bases and the existing story
// ledger. This is a normal Shuffle campaign, with no Survey or Seven Seals rules.
internal sealed class ToranStoryStart
{
    // Canonical roles at the Dragon: Tir, Gremio, Cleo, Viktor, Camille, Tai Ho.
    private static readonly short[] Party = { 8, 2, 1, 35, 3, 32 };
    internal static readonly int[] Companions = { 2, 1, 35, 3, 32, 38 };
    internal bool Applied { get; private set; }
    internal bool Prepared { get; private set; }
    internal bool Arrived { get; private set; }

    internal void BeforeInit(AvatarRuntime runtime, int step)
    {
        if (Applied || GSD1.ChapterManager.GetGameStepSeq(step) != 0) return;
        var game = GSD1.OldSrcBase.game_work ?? throw new InvalidOperationException("No fresh game state.");
        if (runtime.Profile.IncludesTir || runtime.Profile.IsOpenWorld || Companions.Any(id => !runtime.Profile.IsRole(id)))
            throw new InvalidOperationException("Missing castle party roles.");
        Applied = true;
        ToranSurveyCampaign.PrepareStartingParty(game, story: true);
        // The old survey snapshot was taken after leaving HQ. Allow the real
        // vb5a2:0:3 and :13 scenes to add and lock Gremio, Viktor and Cleo.
        // Do not claim the survey's later visits to Kouan and Great Forest.
        game.tmpEventFlagS[35] &= 0xf9;
        game.tmpEventFlagS[39] &= 0xeb;
        game.tmpEventFlagS[47] &= 0x7f;
        // Retain the completed boat approach (vb5i0:0:1, byte 29 bit 5).
        // The post-Dragon EVENTSPL 1 clears the boat toggle.
        game.tmpEventFlagS[38] &= 0xfe;
        var party = game.party_data;
        for (int i = 0; i < Party.Length; i++)
        {
            party.chara_code[i] = Party[i];
            party.narabi[i] = (sbyte)i;
        }
        party.player_kazu = (byte)Party.Length;
        foreach (int role in Companions) game.member_flag[role] = 9;
        // vb5:1:2 adds Yam Koo at 8, then VILLAGEOUT[252,6,4,60,9].
        // vb7:4:4 must run normally: Luc joins, PDEL clears the expedition,
        // then the game sends Tir to the first HQ floor (34,0 at 10,28).
        party.area_no = 1;
        party.vil_no = 6;
        party.map_no = 4;
        party.x = 60;
        party.y = 9;
        party.field_village_flag = 0;
        party.party_ido_syudan = 0;
        runtime.Trace("PERMANENT DEATH castle named Toran. Entering the founding scene with six living fighters.");
    }

    internal void Spawn(AvatarRuntime runtime, int x, int y)
    {
        if (!Applied || Arrived) return;
        var party = GSD1.OldSrcBase.game_work!.party_data;
        if (party.area_no != 1 || party.vil_no != 6 || party.map_no != 4 || x != 60 || y != 9 ||
            party.player_kazu != Party.Length || !Party.Select((id, slot) => party.chara_code[slot] == id).All(ok => ok))
            throw new InvalidOperationException("Castle ceremony did not reconstruct the Dragon party.");
        Arrived = true;
        runtime.Trace("PERMANENT DEATH arrived at the Toran founding ceremony (1/6/4 at 60,9).");
    }

    internal void Complete() => Prepared = true;

    // Native shop gear available around the lake. A helmet/robe must actually
    // fit the replacement, including unusual armor masks. Keep fixed equipment.
    internal static void Equip(GSD1.PLAYER_BASE fighter, byte mask, byte sex,
        IReadOnlyDictionary<ushort, JoiningEquipmentCatalogEntry> catalog)
    {
        var bag = JoiningEquipmentNative.Capture(fighter);
        var locked = bag.Items.Take(bag.Count).Where(i => (i.Equipped & 0x80) != 0).ToList();
        var items = new List<JoiningEquipmentItem>(locked);
        void Wear(byte slot, params ushort[] candidates)
        {
            if (locked.Any(i => (i.Equipped & 0x7f) == slot)) return;
            foreach (ushort id in candidates)
            {
                if (!catalog.TryGetValue(id, out var armor) || !armor.IsArmor ||
                    (armor.Type & 0xe0) != 0x60 + slot * 0x20 || !armor.Compatible(mask, sex)) continue;
                items.Add(new() { Id = id, Equipped = slot });
                return;
            }
        }
        Wear(1, 3, 2);    // Pointy Hat or Headband
        Wear(2, 13, 12);  // Guard Robe or Chest Plate
        Wear(3, 67);      // Wooden Shield
        Wear(4, 28);      // Boots
        if (!catalog.ContainsKey(25) || items.Count >= bag.Items.Length)
            throw new InvalidOperationException("Cannot prepare a castle supply kit.");
        items.Add(new() { Id = 25, Data = 6 }); // one full Medicine
        for (int i = 0; i < bag.Items.Length; i++) bag.Items[i] = i < items.Count ? items[i] : new();
        bag.Count = (byte)items.Count;
        fighter.item = JoiningEquipmentNative.NativeItems(bag);
        fighter.item_kazu = bag.Count;
    }
}

internal sealed partial class AvatarRuntime
{
    internal ToranStoryStart? CastleStart { get; set; }

    partial void PrepareStoryFounders(ref bool wait, ref Action<GSD1.PLAYER_DATA, GSD1.PLAYER_BASE>? initialize, ref Action? commit)
    {
        if (CastleStart is not { Prepared: false } start) return;
        if (!start.Applied || !JoiningEquipmentNative.Ready) { wait = true; return; }
        var catalog = JoiningEquipmentNative.Catalog();
        var defaults = ToranRecruitInitialization.ReadStartingFighters();
        var roll = initialize;
        var founders = new HashSet<int>();
        initialize = (donor, target) =>
        {
            int role = target.chara_no;
            if (!ToranStoryStart.Companions.Contains(role)) { roll?.Invoke(donor, target); return; }
            // Do not keep a late donor's starting level, or give them Tir's
            // attributes. Apply the seed's stat/growth/rune rules before growth.
            var source = defaults[donor.chara_id];
            ToranRecruitInitialization.SetLevelOne(target, source, source);
            target.seicho_type = AvatarNativeData.CloneBytes(donor.seicho_type);
            roll?.Invoke(donor, target);
            int level = role == 38 ? 8 : 18;
            for (int i = 1; i < level; i++) GSD1.BattleBase.g1_level_up(target);
            if (target.level != level || target.max_hp == 0 || !founders.Add(role))
                throw new InvalidOperationException("Castle fighter growth failed for role " + role);
            target.exp = target.status = 0;
            target.hp = target.max_hp;
            GSD1.G_monsyo_h.calc_magic_point(target);
            if (target.buki_data.level is >= 1 and <= 16)
                target.buki_data.level = role == 38 ? (byte)3 : (byte)5;
            ToranStoryStart.Equip(target, donor.soubi_type, donor.sex, catalog);
        };
        commit = () =>
        {
            if (!founders.SetEquals(ToranStoryStart.Companions))
                throw new InvalidOperationException("Incomplete castle party.");
            // Tir is deliberately outside the donor permutation. The canonical
            // GSD1 player record uses equipment mask 0x8a and sex 0.
            var tir = AvatarNativeData.FindBase(CombatCatalog.TirId);
            ToranStoryStart.Equip(tir, 0x8a, 0, catalog);
            // The one skipped Soul Eater advance is va3:1:39 (Odessa).
            // EVENTSPL 15 advances table[1].mahou_kazu, not monsyo_level.
            // Assign exactly one on New Game, including after a later-game run.
            var soul = GSD1.G_monsyo_c_data.monsyo_data_table?[ViktorCheckpointData.SoulEaterRune]
                ?? throw new InvalidOperationException("Missing Soul Eater definition.");
            soul.mahou_kazu = 1;
            GSD1.G_monsyo_h.calc_magic_point(tir);
            if (tir.magic_point[1] == 0) tir.magic_point[1] = 1;
            if (JoiningEquipmentPolicy == JoiningEquipmentPolicy.MatchRole) _joiningEquipmentRoles.UnionWith(founders);
            if (JoiningWeaponPolicy == JoiningWeaponPolicy.TirVariance) _joiningWeaponRoles.UnionWith(founders);
            start.Complete();
            Trace("PERMANENT DEATH castle party prepared once: six Lv18 fighters, weapon Lv5, Yam Koo Lv8 in reserve, 5000 potch.");
        };
    }
}

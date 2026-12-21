extern alias GSD1;
extern alias GSD2;

using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Suikoden2;
using SuikodenRandomizer.Suikoden2Plugin;

namespace SuikodenRandomizer.Unified;

// Resolve a loose rune orb only at the shop. Once equipped, the save binding
// holds its rune ID and the inventory position is free to change.
internal static class OrbInventory
{
    private const int Riou = Gsd2CharacterCatalog.ProtagonistId;
    private const int BrightShield = 13;
    private const int RightHand = 1;

    internal static bool HasStoryRune(int game) => game switch
    {
        1 => FirstParty(out _) is not null,
        2 => SecondHero(GSD2.OldSrcBase.game_work) is not null,
        _ => false
    };

    internal static IReadOnlyList<OrbChoice> Choices(int game) => Enumerate(game, null).ToArray();

    internal static bool IsAvailable(int game, OrbChoice choice) => TryResolve(game, choice, out _);

    internal static bool TryResolve(int game, OrbChoice saved, out OrbChoice actual)
    {
        foreach (var current in Enumerate(game, saved))
        {
            // Never use display text as an identity or follow a different copy after sale.
            if (current.Owner != saved.Owner || current.Slot != saved.Slot ||
                current.Item != saved.Item || current.Rune != saved.Rune) continue;
            actual = current;
            return true;
        }
        actual = default;
        return false;
    }

    private static IEnumerable<OrbChoice> Enumerate(int game, OrbChoice? address) => game switch
    {
        1 => FirstChoices(address),
        2 => SecondChoices(address),
        _ => Array.Empty<OrbChoice>()
    };

    internal static string RuneName(int game, int rune) => (game, rune) switch
    {
        (1, ViktorCheckpointData.SoulEaterRune) => "Soul Eater",
        (2, BrightShield) => "Bright Shield",
        (1, 2) or (2, 1) => "Fire Rune",
        (1, 3) or (2, 3) => "Water Rune",
        (1, 4) or (2, 5) => "Wind Rune",
        (1, 5) or (2, 9) => "Lightning Rune",
        (1, 6) or (2, 7) => "Earth Rune",
        (1, 7) or (2, 12) => "Resurrection Rune",
        (1, 8) => "Boar Rune",
        (1, 9) => "Shrike Rune",
        (1, 10) => "Falcon Rune",
        (1, 11) => "Blaze Rune",
        (1, 12) => "Gadget Rune",
        (1, 13) => "Clone Rune",
        (1, 14) => "Double-Jab Rune",
        (1, 15) => "Killer Rune",
        (1, 16) => "Counter Rune",
        (1, 17) => "Spark Rune",
        (1, 18) => "Haziness Rune",
        (1, 19) => "Gale Rune",
        (1, 20) => "Sunbeam Rune",
        (1, 21) => "Speed Rune",
        (1, 22) => "Fortune Rune",
        (1, 23) => "Prosperity Rune",
        (1, 24) => "Champion's Rune",
        (1, 25) => "Turtle Rune",
        (1, 26) => "Phero Rune",
        (1, 27) or (2, 2) => "Rage Rune",
        (1, 28) or (2, 4) => "Flowing Rune",
        (1, 29) or (2, 6) => "Cyclone Rune",
        (1, 30) or (2, 8) => "Mother Earth Rune",
        (1, 31) or (2, 10) => "Thunder Rune",
        (2, 15) => "Blinking Rune",
        (2, 16) => "Darkness Rune",
        _ => ""
    };

    // Only narabi's active prefix owns accessible pockets. A character can remain
    // staged in player_data after leaving the party or while a save is loading.
    private static GSD1.PLAYER_DATA? FirstParty(out List<GSD1.PLAYER_BASE> fighters)
    {
        fighters = new List<GSD1.PLAYER_BASE>(6);
        var game = GSD1.OldSrcBase.game_work;
        if (game?.party_data is not { chara_code: { } ids, narabi: { } order } party ||
            game.player_data is not { } residents) return null;
        var codes = new int[Math.Min(6, ids.Count)];
        var indices = new int[Math.Min(6, order.Count)];
        for (int i = 0; i < codes.Length; i++) codes[i] = ids[i];
        for (int i = 0; i < indices.Length; i++) indices[i] = order[i];
        IReadOnlyList<int> slots;
        try { slots = AvatarPartyLayout.GetActiveResidentSlots(codes, indices, party.player_kazu); }
        catch (InvalidOperationException) { return null; }
        GSD1.PLAYER_DATA? tir = null;
        foreach (int slot in slots)
        {
            if (slot >= residents.Count || residents[slot] is not { player_base: { } fighter } actor ||
                actor.chara_id != codes[slot] || fighter.chara_no != codes[slot]) return null;
            fighters.Add(fighter);
            if (fighter.chara_no == CombatCatalog.TirId &&
                fighter.monsyo_data?.monsyo_id == ViktorCheckpointData.SoulEaterRune) tir = actor;
        }
        return tir;
    }

    private static IEnumerable<OrbChoice> FirstChoices(OrbChoice? address)
    {
        var tir = FirstParty(out var fighters);
        if (tir is null || GSD1.G_monsyo_c_data.monsyo_data_table is not { } catalog) yield break;
        foreach (var fighter in fighters)
        {
            if (address is { } target && target.Owner != fighter.chara_no) continue;
            if (fighter.item is not { } pockets || fighter.item_kazu > 9 || fighter.item_kazu > pockets.Count) continue;
            for (int slot = 0; slot < fighter.item_kazu; slot++)
            {
                if (address is { } saved && slot != saved.Slot) continue;
                if (pockets[slot] is not { soubi: 0 } item) continue;
                // Loose orbs and rune pieces have distinct item IDs. Confirm the
                // inverse with the same native lookup used by the rune shop.
                int rune = item.item_id switch
                {
                    >= 62 and <= 66 => item.item_id - 60,
                    >= 135 and <= 153 => item.item_id - 127,
                    164 => 7,
                    >= 165 and <= 169 => item.item_id - 138,
                    _ => 0
                };
                // Only the additional protagonist slot ignores personal locks.
                // Never accept pieces, the story rune, or an unreturnable orb.
                if (!StoryRuneSelection.Supports(1, rune) || rune >= catalog.Count || catalog[rune] is not { } definition ||
                    (definition.type & 255) != (rune is >= 8 and <= 13 ? 1 : rune is >= 14 and <= 26 ? 2 : 0) ||
                    GSD1.h_monsyo_c.GetMonsyoItemId(rune) != item.item_id) continue;
                yield return new OrbChoice(fighter.chara_no, slot, item.item_id, rune, RuneName(1, rune));
            }
        }
    }

    private static GSD2.C_VARIA_DAT? SecondHero(GSD2.GAME_WORK? game)
    {
        if (game?.party_data?.party_cha_no is not { } party ||
            game.chara_data?.c_varia_dat is not { Count: > Riou } fighters ||
            fighters[Riou] is not { mon_eqp: { Count: 3 } attached } hero ||
            attached[RightHand] != BrightShield) return null;
        for (int slot = 0; slot < Math.Min(6, party.Count); slot++)
            if (party[slot] == Riou) return hero;
        return null;
    }

    private static IEnumerable<OrbChoice> SecondChoices(OrbChoice? address)
    {
        var game = GSD2.OldSrcBase.game_work;
        if (game is null || SecondHero(game) is not { } hero || game.party_data.party_item is not { } bag ||
            game.ovit_data?.embl_data is not { } catalog ||
            game.chara_data.c_kotei_dat is not { Count: > Riou } definitions ||
            definitions[Riou] is not { mon_kosu_type: { Count: >= 3 } levels } role ||
            (!Gsd2EquipmentRules.Unrestricted && hero.level < levels[RightHand])) yield break;
        for (int slot = 0; slot < bag.Count; slot++)
        {
            if (address is { } saved && slot != saved.Slot) continue;
            // 0x20 is the orb inventory kind. Armor and supplies can have exactly
            // the same item number. Keep the separate hand's supported spells.
            if (bag[slot] is not { use_cnt: 0x20 } item) continue;
            byte rune = item.item_no;
            if (!Gsd2CharacterCatalog.SupportsRune(rune) || hero.mon_eqp.Contains(rune) ||
                rune >= catalog.Count || catalog[rune] is not { } definition ||
                !AllowsRightHandSpell(game, role, definition, rune)) continue;
            yield return new OrbChoice(0, slot, rune, rune, RuneName(2, rune));
        }
    }

    // On the supported build G2_embl_seigen(place 8) also calls G2_eqp_chk(1,7)
    // at 0x181A2E9F1. That last check forbids *replacing* Bright Shield. This
    // separate slot must pass the orb's eligibility rules without unlocking
    // the native right hand or mutating its equipment or story flags.
    private static bool AllowsRightHandSpell(GSD2.GAME_WORK game, GSD2.C_KOTEI_DAT role,
        GSD2.EMBL_DATA orb, byte rune)
    {
        bool unlocked = Gsd2EquipmentRules.Unrestricted;
        if (orb.info is not { Count: > 0 } flags || (flags[0] & (unlocked ? 0x70 : 0x20)) == 0 ||
            orb.magic_no is not { Count: > 0 } spells || spells[0] == 0 ||
            game.magi_data is not { } magic || spells[0] >= magic.Count || magic[spells[0]] is not { } first ||
            game.table_data?.ms_table is not { Count: >= 32 } restricted) return false;
        if (unlocked) return true;
        // The ordinary magic orbs are outside the stock restricted list.
        for (int i = 0; i < 32; i++)
        {
            if (restricted[i] != rune) continue;
            if (role.monsyo_seigen is not { Count: >= 4 } allow || (allow[i / 8] & (1 << (i % 8))) == 0) return false;
            break;
        }
        // An orb checks the first spell's element. Odd elements occupy the high
        // nibble, even elements the low. Blinking has no affinity requirement.
        int element = first.atrb;
        if (element is 0 or 8) return true;
        int pair = (element - 1) / 2;
        int mask = (element & 1) == 1 ? 0xf0 : 0x0f;
        return element < 8 && role.mon_zoku_aisyo is { } affinity && pair < affinity.Count &&
            (affinity[pair] & mask) != 0;
    }
}

extern alias GSD1;

using System;
using System.Linq;
using System.Security.Cryptography;

namespace SuikodenRandomizer.AvatarPlugin;

// Restore only the original boss slots whose entrance story scripts are bypassed
// in Seven Seals. Their local completion bits are native save state, not seals.
internal sealed partial class ToranDiscoveryBoss
{
    private sealed record Scene(int Index, int Flag, int Image, string Hash, byte[] Form);
    private sealed record OriginalBoss(string Village, int Room, int Size, string Bank, string FirstActor, int Definitions,
        byte Flag, byte Mask, byte Left, byte Right, byte Top, byte Bottom, Scene Trigger, Scene[] Retire)
    {
        internal byte[] Approach { get; } = Mask == 0 ? [11, Left, Right, 12, Top, Bottom, 6] : [8, Flag, Mask, 11, Left, Right, 12, Top, Bottom, 6];
        internal bool Contains(int x, int y) => x >= Left && x <= Right && y >= Top && y <= Bottom;
        internal bool NativeCleared => GSD1.OldSrcBase.game_work?.tmpEventFlagS is { } flags && flags.Count > Flag && (flags[Flag] & Mask) != 0;
        internal bool BankAvailable => GSD1.OldSrcBase.global_work?.village_c?.mapVillage?.opd_ext_patch is { Count: > 0 } banks && banks[0]?.id == Bank;
    }

    private static readonly OriginalBoss Neclord = new("ve3", 23, 17, "ve3_map_20_battle_01", "ve3_map_20_battle_01_monster_data_00", 1,
        206, 16, 38, 40, 59, 61, // Shorten original y59-63 to leave the south exit at y62-66 free.
        new(0, 3, 121, "7FE64A2F24DAF6168983118166C5F8D810D4E6F33F321FFAE94C828FDC5EE968", [7, 206, 1, 8, 206, 2, 11, 38, 40, 12, 59, 63, 6, 6, 6, 6, 6]),
        [new(1, 1, 121, "955DC4310C49B37A4AE20D5143FE16C6C7AB588D3C166DE2640C9EDBA73705B9", [7, 206, 2, 8, 206, 16, 6, 6, 6, 6, 6]),
        new(12, 16, 0, "EFB34038A00AD5AF91440375A5F2006E83B0DF21F2CC26DEDA066027A30F234D", [7, 206, 2, 8, 206, 16, 6, 6, 6, 6, 6]),
        new(13, 16, 0, "EFEB9A97E053E72DD237FD8D395A834ACFEC2E14F38E744C22507BAA158BDE26", [7, 206, 1, 8, 206, 4, 6, 6, 6, 6, 6])]);

    private static readonly OriginalBoss Crystal = new("vf2", 9, 6, "vf2_map_09_battle_01", "vf2_map_09_battle_01_monster_data_00", 2,
        209, 128, 35, 41, 10, 22,
        new(0, 515, 188, "4ED0B5011194D3119DA4A547568AC62B0474DABB69843DFE814FD15845EC6FA0", [7, 209, 1, 8, 209, 128, 11, 35, 41, 12, 10, 22, 6, 6, 6, 6, 6]), []);

    // The bank borrows monster definitions from the Sonya room, but selects actor 1.
    private static readonly OriginalBoss Venus = new("vs1", 6, 8, "vs1_map_06_battle_01", "vs1_map_02_battle_01_monster_data_00", 2,
        214, 128, 16, 22, 34, 36,
        new(2, 515, 184, "31B25A62D414A4341C7A47CB03BC72726FAB528A14059259F3C03F3A634E50E7", [7, 214, 2, 8, 214, 128, 11, 16, 22, 12, 34, 36, 6, 6, 6, 6, 6]),
        [new(0, 3, 10, "022F7C6A37A85A88BD9AD3D067DB6CB8C846677B672E60E99A8BB1310F67C6AD", [7, 214, 2, 8, 214, 4, 11, 16, 22, 12, 39, 41, 6, 6, 6, 6, 6])]);

    // Sonya's native 214:8/32 flags also drive other fortress rooms and exits.
    // Use independent snapshot-bound progress (Mask 0), never set those flags.
    private static readonly OriginalBoss Sonya = new("vs1", 2, 16, "vs1_map_02_battle_01", "vs1_map_02_battle_01_monster_data_00", 2,
        214, 0, 24, 28, 23, 25,
        new(0, 3, 10, "79954A0C4224993EA5D0918048D4E520505E96F93CA8D812FC45CC67296CB2A5", [7, 214, 4, 8, 214, 8, 11, 24, 28, 12, 23, 25, 6, 6, 6, 6, 6]),
        [new(1, 1, 10, "5EA692C5FE9C500CF9243E87FC661870CE89DB0A7719C9DED94922D93F5ED76C", [7, 214, 8, 8, 214, 32, 11, 24, 28, 12, 24, 27, 6, 6, 6, 6, 6]),
        new(8, 16, 0, "260F778FDF4DA2296486B64144C70480908D7BAF61F079767EFF430EB0A9B0B0", [7, 214, 8, 8, 214, 32, 6, 6, 6, 6, 6]),
        new(9, 16, 0, "119017BC6839CBBC9398223983061688DC311B4A7012C5F11CF446FB3952D6B1", [7, 214, 32, 8, 214, 16, 11, 28, 28, 12, 19, 19, 6, 6, 6, 6, 6]),
        new(10, 0, 0, "36A51AD3EE2C43E01679667FF67B422B37A7482C7A936F695619B3AE4BD35EF4", [7, 214, 32, 8, 214, 16, 11, 22, 23, 12, 36, 38, 6, 6, 6, 6, 6])]);

    private static readonly OriginalBoss[] Restored = { Neclord, Crystal, Venus, Sonya };
    private OriginalBoss? _originalPending, _originalRetry;
    internal bool NeclordPending => _originalPending == Neclord;
    internal bool SonyaDefeated { get; set; }

    private bool Cleared(OriginalBoss boss) => boss != Sonya ? boss.NativeCleared : SonyaDefeated ||
        GSD1.OldSrcBase.game_work?.tmpEventFlagS is { Count: > 214 } flags && (flags[214] & 32) != 0;

    private static bool SevenSeals(ToranCampaign run) => run.Liberation is null && run.Seals.Guarded && ToranOpenParty.Enabled(run);
    private static OriginalBoss? Here() => GSD1.OldSrcBase.game_work?.party_data is { field_village_flag: 0 } party &&
        GSD1.OldSrcBase.global_work?.village_c?.vil?.name is { } village
        ? Restored.FirstOrDefault(b => b.Village == village && b.Room == party.map_no) : null;

    internal void PrepareOriginalBosses(ToranCampaign run, string village, int map, GSD1.EVENT_VL room)
    {
        if (!SevenSeals(run) || Restored.FirstOrDefault(b => b.Village == village && b.Room == map) is not { } boss ||
            room.mapEventMax != boss.Size || room.eventDat is not { } events || events.Count != boss.Size) return;
        // Exact original script fingerprints: fail closed on an unknown room.
        // Retire only the companion story scenes that would stage a fixed cast.
        if (!Matches(boss.Trigger) || boss.Retire.Any(scene => !Matches(scene))) return;
        var trigger = events[boss.Trigger.Index];
        trigger.flag1 = trigger.image = trigger.x = trigger.y = 0;
        trigger.eventPut = new(Array.Empty<byte>());
        trigger.eventForm = new(boss == Sonya && Cleared(boss) ? Never : boss.Approach);
        trigger.eventCom = new(boss == Sonya && Cleared(boss) ? End : DragonBattle);
        foreach (var scene in boss.Retire)
        {
            var entry = events[scene.Index];
            entry.eventForm = new(Never);
            entry.eventCom = new(End);
            if (entry.eventPut is { Count: > 0 }) entry.eventPut = new(Never);
        }
        run.Runtime.Trace($"SEVEN SEALS restored {boss.Bank} in {boss.Village}/{boss.Room}.");

        bool Matches(Scene scene) => events[scene.Index] is { } row && row.flag1 == scene.Flag && row.image == scene.Image &&
            ToranDiscoveryChest.BytesMatch(row.eventForm, scene.Form) && row.eventCom is { } command &&
            Convert.ToHexString(SHA256.HashData(command.ToArray())) == scene.Hash;
    }

    private static bool OriginalTrigger(OriginalBoss boss, GSD1.Event_c driver) => driver.eventWK is { flag1: 0, image: 0, x: 0, y: 0 } row &&
        ToranDiscoveryChest.BytesMatch(row.eventForm, boss.Approach) && ToranDiscoveryChest.BytesMatch(row.eventCom, DragonBattle);

    internal void CheckOriginalRetry()
    {
        if (Here() is not { } boss)
        {
            _originalPending = _originalRetry = null;
            return;
        }
        if (_originalPending != boss) _originalPending = null;
        if (_originalRetry != boss || GSD1.OldSrcBase.global_work?.village_c?.player is { } player &&
            player.map_x > 0 && player.map_y > 0 && !boss.Contains(player.map_x, player.map_y)) _originalRetry = null;
    }

    internal void CheckOriginalGate(ToranCampaign run, GSD1.Event_c driver, ref byte eligible)
    {
        if (SevenSeals(run) && Here() is { } boss && OriginalTrigger(boss, driver) &&
            (_originalPending == boss || _originalRetry == boss || Cleared(boss) || !boss.BankAvailable)) eligible = 0;
    }

    internal bool InspectOriginal(ToranCampaign run, GSD1.Event_c driver)
    {
        if (!SevenSeals(run) || Here() is not { } boss || driver.eventNo != boss.Trigger.Index || driver.eventComTMPindex != 0 ||
            !OriginalTrigger(boss, driver) || !ToranDiscoveryChest.BytesMatch(driver.eventComTMP, DragonBattle)) return false;
        if (_originalPending == boss || _originalRetry == boss || Cleared(boss) || !boss.BankAvailable)
        {
            Replace(driver, End);
            return true;
        }
        _originalPending = boss;
        run.Runtime.Trace($"SEVEN SEALS battle requested: {boss.Bank}.");
        return true;
    }

    internal void OriginalVictory(ToranCampaign run)
    {
        if (!SevenSeals(run) || _originalPending is not { } boss || Here() != boss || Cleared(boss) ||
            GSD1.OldSrcBase.game_work is not { battle_data: { } battle, tmpEventFlagS: { } flags } || flags.Count <= boss.Flag ||
            ToranDiscoveryBattles.OriginalGround(battle) is not { monster_data: { } definitions } ground || ground.id != boss.Bank ||
            definitions.Count != boss.Definitions || definitions[0]?.id != boss.FirstActor ||
            GSD1.BattleBase.battle_work is not { monster_kazu: 1, player_kazu: >= 1 and <= 6 } work || work.pm_kazu != work.player_kazu + 1 ||
            work.flg_table is { Count: > 2 } resultFlags && resultFlags[2] ||
            work.pm_data is not { } actors || actors.Count <= work.pm_kazu || actors[work.pm_kazu] is not { hp: 0 }) return;
        for (int i = 1; i <= work.player_kazu; i++)
        {
            if (actors[i] is not { hp: > 0, dead_flg: 0 }) continue;
            // These original completion bits only control the individual boss sites;
            // never set their entrance, battle-start or neighboring scene flags.
            if (boss == Sonya) SonyaDefeated = true;
            else flags[boss.Flag] |= boss.Mask;
            run.Runtime.Trace($"SEVEN SEALS defeated: {boss.Bank}.");
            return;
        }
    }

    private void EndOriginal()
    {
        if (_originalPending is not { } boss) return;
        _originalPending = null;
        _originalRetry = Cleared(boss) ? null : boss;
    }
}

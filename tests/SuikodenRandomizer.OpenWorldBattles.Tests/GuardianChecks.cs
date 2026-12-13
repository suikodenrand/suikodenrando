using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Treasure;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class ToranCampaign
{
    internal static ToranCampaign? Current;
    internal AvatarRuntime Runtime => AvatarRuntime.Current!;
    internal LiberationSealPlan Seals { get; init; } = new("TEO", false, SealTravel.Progressive);
    private int _sealProgress;
    internal int SealMask => _sealProgress;
    internal object? Liberation { get; set; }
    internal readonly FixtureBoss Boss = new();
    internal sealed class FixtureBoss { internal bool NeclordPending; }
    private int SealMaskFor(GAME_WORK game) => SealMask;
    internal int Receipts;
    internal List<string> ArrowReceipts = new();
    internal List<string> Learned = new();
    internal void Notify(string message, bool arrows = false)
    {
        if (arrows) ArrowReceipts.Add(message);
        if (message.StartsWith("Soul Eater", StringComparison.Ordinal)) Learned.Add(message);
        else Receipts++;
    }
    partial void ChallengeKeeper(int stars, Event_c driver);
    internal void Keeper(int stars, Event_c driver) => ChallengeKeeper(stars, driver);
}

internal static class ToranOpenParty
{
    internal static bool Enabled(ToranCampaign run) => ToranCampaign.Current == run;
}

internal static class ToranDiscoveryChest
{
    internal static void CreditKeyChest(ToranCampaign run, TreasureChest chest) { }
    internal static bool BytesMatch(Il2CppStructArray<byte> actual, IReadOnlyList<byte> expected) =>
        actual.ToArray().SequenceEqual(expected);
}

internal static class ToranDialogueText
{
    internal static string Pickup(string message) => message;
    internal static string Seal(int stars, string source) => source;
}

internal static class LiberationEncounters
{
    internal static bool Victory;
    internal static bool DefeatedAll() => Victory;
}

internal static class GuardianChecks
{
    private static void CheckOrdinaryColors()
    {
        const string seed = "TEO";
        var runtime = AvatarRuntime.Current!;
        runtime.CampaignRules = new(OpenWorldFeatures.None);
        var monsters = Enumerable.Range(0, 512).Select(i => "monster-" + i).ToArray();
        var colors = monsters.Select(m => ToranEncounterPlan.EnemyColor(seed, m)).ToArray();
        if (colors.Distinct().Count() != 11 || colors.Count(c => c == 0xffffff) is < 100 or > 200 ||
            !colors.SequenceEqual(monsters.Select(m => ToranEncounterPlan.EnemyColor(seed, m))) ||
            colors.SequenceEqual(monsters.Select(m => ToranEncounterPlan.EnemyColor("GREMIO", m))))
            throw new Exception("The seeded palette did not mix original and variant colors.");
        var changed = new MONSTER_DATA_SO { id = monsters[Array.FindIndex(colors, c => c != 0xffffff)] };
        var stock = new MONSTER_DATA_SO { id = monsters[Array.IndexOf(colors, 0xffffff)] };
        var row = new MONSTER_PARTY_DATA_SO { monster_kazu = 3, monster_code = new byte[] { 1, 2, 1, 0, 0, 0 } };
        var bank = new VIL_BATTLE_SO { id = "plain", monster_data = new[] { changed, stock }, monster_party = new[] { row } };
        var game = OldSrcBase.game_work;
        game.battle_data = new() { battle_ground = bank };
        var views = Enumerable.Range(0, 4).Select(_ => new ActorView()).ToArray();
        views[1].anime_sp.opd_data = views[3].anime_sp.opd_data = changed.opd_data;
        views[2].anime_sp.opd_data = stock.opd_data;
        BattleBase.battle_work = new() { b_chara = views };
        if (!ToranDiscoveryBattles.Ready() || bank != game.battle_data.battle_ground)
            throw new Exception("A palette-only encounter cloned the battle.");
        SealGuardians.Palette();
        var expected = ToranDiscoveryBattles.Tint(views[1].anime_sp.color, ToranEncounterPlan.EnemyColor(seed, changed.id));
        SealGuardians.Palette();
        if (expected.a != .75f || views[0].anime_sp.opd_sprite.Last != default || views[2].anime_sp.opd_sprite.Last != default ||
            views[1].anime_sp.opd_sprite.Last != expected || views[3].anime_sp.opd_sprite.Last != expected)
            throw new Exception("Enemy palette leaked, darkened or ignored the selected art.");
        ToranDiscoveryBattles.Release();
        var other = new ActorView();
        other.anime_sp.opd_data = changed.opd_data;
        BattleBase.battle_work = new() { b_chara = new[] { other } };
        SealGuardians.Palette();
        row.data.function_index[0] = 1;
        ToranDiscoveryBattles.Ready();
        SealGuardians.Palette();
        ToranDiscoveryBattles.Release();
        row.data.function_index[0] = 0;
        ToranCampaign.Current = null;
        ToranDiscoveryBattles.Ready();
        SealGuardians.Palette();
        ToranDiscoveryBattles.Release();
        if (other.anime_sp.opd_sprite.Last != default) throw new Exception("Palette leaked into a scripted or story fight.");
        Console.WriteLine("Verified ten enemy colors, stock art, repeated draws, alpha and battle isolation.");
    }

    internal static void Run()
    {
        void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException(label);
        }
        var bossDifficulty = new EncounterDifficulty(true, new(1, 99), new(65, 255), new(2, 2), new(0, 0));
        AvatarRuntime.Current = new()
        {
            ActiveSlots = [0],
            CampaignRules = new(OpenWorldFeatures.Bosses, OpenWorldRecruitmentMode.Nuzlocke, 2, 1, true,
                EncounterDifficulty.Enemies, bossDifficulty)
        };
        var run = ToranCampaign.Current = new();
        var game = OldSrcBase.game_work = new();
        var tir = game.player_base[1];
        var guest = game.player_base[0];
        game.party_data.chara_code[0] = (byte)tir.chara_no;
        tir.level = 40;
        tir.hp = 1;
        var soul = G_monsyo_c_data.monsyo_data_table[1];
        run.SyncSoulEater(game);
        Check(soul.mahou_kazu == 1 && tir.magic_point[1] == 1 && guest.magic_point[1] == 0, "First spell or wrong caster.");
        tir.magic_point[1] = 0;
        var room = OldSrcBase.global_work.village_c.mapVillage;
        var original = room.opd_ext_patch;
        SealGuardians.Update();
        var leases = new List<AsyncOperationHandle<VIL_BATTLE_SO>>();
        for (int i = 1; i <= 5; i++)
        {
            var id = ToranEncounterPlan.Guardian("TEO", i).Bank;
            var handle = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.Handles["gsd1-classic-battle-" + id];
            leases.Add(handle);
            handle.IsDone = true;
            handle.Status = AsyncOperationStatus.Succeeded;
            handle.Result = new VIL_BATTLE_SO
            {
                id = id,
                monster_data = new[] { new MONSTER_DATA_SO { id = id + "_monster_data_00", level = 30, hp = 3700 } },
                monster_party = new[] { new MONSTER_PARTY_DATA_SO
                {
                    monster_kazu = 1, party_flg = 0, monster_code = new byte[] { 1, 0, 0, 0, 0, 0 }
                } }
            };
        }
        var driver = new Event_c();
        for (int stars = 1; stars <= 7; stars++)
        {
            var (bank, mask, _) = run.Seals.Chests.FirstOrDefault(s => s.Stars == stars);
            void Start()
            {
                if (mask == 0) run.Keeper(stars, driver);
                else
                {
                    if (!S1TreasureCatalog.TryGetChest(bank, mask, out var chest)) throw new Exception("Unknown seal.");
                    driver.eventWK.eventPut = new(new byte[] { 8, (byte)bank, mask, 6, 0, 6, 6, 6, 6 });
                    driver.eventComTMP = new(chest.Script.ToArray());
                    SealGuardians.GuardChest(driver);
                }
            }
            Start();
            Check(driver.eventComTMP.ToArray().SequenceEqual(new byte[] { 71, 0, 253 }) &&
                (game.tmpEventFlagS[bank] & mask) == 0, "Reward before the challenge.");
            game.battle_data = new();
            SealGuardians.Begin();
            LiberationEncounters.Victory = true;
            SealGuardians.Reward();
            Check(room.opd_ext_patch == original && run.Receipts == stars - 1, "An unrelated fight claimed a seal.");
            var runtime = AvatarRuntime.Current!;
            var previousRules = runtime.CampaignRules;
            foreach (bool win in new[] { false, true })
            {
                runtime.CampaignRules = new(OpenWorldFeatures.Bosses, OpenWorldRecruitmentMode.Nuzlocke, 2, 1, true,
                    EncounterDifficulty.Enemies, bossDifficulty, EncounterVariety.None, sevenSealsV8: true, nearVanilla: true);
                Start();
                var donor = room.opd_ext_patch![0];
                game.battle_data = new() { battle_ground = donor };
                SealGuardians.Begin();
                Check(room.opd_ext_patch == original && SealGuardians.Stars(game.battle_data) == stars, "Room bank not restored.");
                var source = donor.monster_data[0];
                var savedRules = runtime.CampaignRules;
                foreach (var profile in new[] { SevenSealsDifficulty.Original, SevenSealsDifficulty.Hard, SevenSealsDifficulty.Expert })
                {
                    runtime.CampaignRules = new(OpenWorldFeatures.Bosses, OpenWorldRecruitmentMode.Roster, 1, 1, true,
                        EncounterDifficulty.Enemies, bossDifficulty, EncounterVariety.None, sevenSealsV10: true, difficulty: profile);
                    var planned = ToranEncounterPlan.CampaignStrength(runtime.CampaignRules, runtime.CampaignSeed,
                        source.id, source.level, [source.hp, .. source.noryoku.ToArray()], stars, EncounterDifficulty.Bosses, 40, false, stars - 1);
                    Check(ToranDiscoveryBattles.Ready() && ToranDiscoveryBattles.ExperiencePartyLevel(runtime) == 40 &&
                        game.battle_data.battle_ground.monster_data[0] is { } live && live.level == planned.Level &&
                        live.hp == planned.Stats[0] && SealGuardians.Stars(game.battle_data) == stars,
                        "Guardian missed v10 scaling or the original battle-entry median.");
                    ToranDiscoveryBattles.Release();

                    // A retry after levelling up must recalculate the guardian even with XP limits off.
                    tir.level = win ? 99 : 78;
                    runtime.CampaignRules = new(OpenWorldFeatures.Bosses, OpenWorldRecruitmentMode.Roster, 1, 1, true,
                        EncounterDifficulty.Enemies, bossDifficulty, EncounterVariety.None, sevenSealsV11: true,
                        difficulty: profile, graduatedExperience: false);
                    Check(ToranDiscoveryBattles.Ready() && SealGuardians.Stars(game.battle_data) == stars &&
                        game.battle_data.battle_ground.monster_data[0] is { } raised &&
                        raised.level >= tir.level && raised.level <= Math.Min(99, tir.level + 4) &&
                        raised.hp > source.hp && ToranDiscoveryBattles.ExperiencePartyLevel(runtime) is null,
                        $"Guardian {stars} on {profile} missed the level {tir.level} party.");
                    ToranDiscoveryBattles.Release();
                    runtime.CampaignRules = new(OpenWorldFeatures.Bosses, OpenWorldRecruitmentMode.Roster, 1, 1, true,
                        EncounterDifficulty.Enemies, bossDifficulty, EncounterVariety.None, sevenSealsV12: true,
                        difficulty: profile, graduatedExperience: false);
                    var withBonus = ToranEncounterPlan.CampaignStrength(runtime.CampaignRules, runtime.CampaignSeed,
                        source.id, source.level, [source.hp, .. source.noryoku.ToArray()], stars, EncounterDifficulty.Bosses,
                        tir.level, false, stars - 1);
                    Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground.monster_data[0].hp == withBonus.Stats[0] &&
                        (!win || stars < 6 || profile != SevenSealsDifficulty.Expert || withBonus.Stats[0] >= 36000),
                        "Guardian HP was truncated while copying the endgame battle definition.");
                    ToranDiscoveryBattles.Release();
                    Check(game.battle_data.battle_ground == donor && source.level == 30 && source.hp == 3700,
                        "High-level guardian modified the definition used for retries.");
                    tir.level = 40;
                }
                runtime.CampaignRules = savedRules;
                Check(ToranDiscoveryBattles.Ready() && game.battle_data.battle_ground.id == donor.id &&
                    game.battle_data.battle_ground.monster_data[0].level == 42, "Guardian was shuffled twice or missed adaptive boss rules.");
                var expected = ToranEncounterPlan.CampaignStrength(runtime.CampaignRules, runtime.CampaignSeed,
                    source.id, source.level, [source.hp, .. source.noryoku.ToArray()], stars, bossDifficulty, 40, false, stars - 1);
                Check(game.battle_data.battle_ground.monster_data[0].hp == expected.Stats[0],
                    "Guardian did not use the earned seal count before victory.");
                var views = new[] { new ActorView(), new ActorView() };
                views[1].anime_sp.opd_data = donor.monster_data[0].opd_data;
                BattleBase.battle_work = new() { b_chara = views };
                SealGuardians.Palette();
                Check(views[0].anime_sp.opd_sprite.Last == default && views[1].anime_sp.opd_sprite.Last.a == .75f &&
                    views[1].anime_sp.opd_sprite.Last != views[1].anime_sp.color, "Palette changed the wrong actor or alpha.");
                LiberationEncounters.Victory = win;
                SealGuardians.Reward();
                SealGuardians.Reward();
                SealGuardians.End();
                ToranDiscoveryBattles.Release();
                runtime.CampaignRules = previousRules;
                int count = win ? stars : stars - 1;
                int rank = 1 + count / 2;
                Check(run.SoulLevel == rank && soul.mahou_kazu == rank && run.Learned.Count == rank - 1,
                    "Guardian retry credited a spell early or twice.");
                Check(tir.magic_point[1] == 0 && tir.magic_point[rank] == (win && stars % 2 == 0 ? 1 : 0),
                    "Guardian reward refilled charges or skipped a tier.");
                tir.magic_point[rank] = 0;
                Check(run.Receipts == (win ? stars : stars - 1) && LiberationSealPlan.Has(run.SealMask, stars) == win &&
                    (mask == 0 || ((game.tmpEventFlagS[bank] & mask) != 0) == win), "Failed retry, flag or duplicate receipt.");
            }
            Start();
            Check(driver.eventComTMP[0] == 253 && room.opd_ext_patch == original, "Won guardian started twice.");
        }
        Check(run.Learned.Last().Contains("Final Judgment", StringComparison.Ordinal), "Wrong final spell.");
        var stats = new Il2CppStructArray<byte>(8);
        ToranDiscoverySoulStatus.Postfix(tir, stats);
        Check(stats.ToArray().SequenceEqual(new byte[] { 0, 1, 0, 1, 0, 1, 0, 1 }), "Status MP pairs.");
        BattleBase.battle_work = new()
        {
            p_battle_data = new P_BATTLE_DATA[]
        {
            new() { player_data = new() { player_base = guest } },
            new() { player_data = new() { player_base = tir } }
        }
        };
        ToranDiscoverySoulWindow.Prefix(1, out byte old);
        var preview = new PLAYER_BASE();
        ToranDiscoverySoulRest.Postfix(preview);
        ToranDiscoverySoulWindow.Finalizer(old);
        ToranDiscoverySoulRest.Postfix(guest);
        Check(preview.magic_point[4] == 1 && guest.magic_point[4] == 0 && tir.magic_point[4] == 0, "Preview leaked MP.");
        tir.magic_point[1] = 7;
        ToranDiscoverySoulRest.Postfix(tir);
        Check(tir.magic_point.ToArray().SequenceEqual(new byte[] { 0, 7, 1, 1, 1 }), "Inn lost natural charges.");
        run.ReleaseSoulEater();
        Check(soul.mahou_kazu == 0, "Spell table leaked outside Seven Seals.");
        soul.mahou_kazu = 4;
        tir.magic_point[4] = 0;
        run.SyncSoulEater(game);
        Check(tir.magic_point[4] == 0, "Reload granted spent MP.");
        run.ReleaseSoulEater();
        soul.mahou_kazu = 0;
        run.SyncSoulEater(game);
        Check(tir.magic_point[4] == 1 && run.Learned.Count == 3, "Older save did not catch up quietly.");
        run.ReleaseSoulEater();
        CheckSharedSeal();
        CheckOrdinaryColors();
        ToranCampaign.Current = null;
        SealGuardians.Update();
        Check(leases.All(h => h.Released) && run.SealMask == 127, "Missing release or seal.");
        Console.WriteLine("Seven guardian adapter replays passed, including canceled battles, tint, retries, ownership and one-time awards.");
        CheckFortress();
        global::Program.CheckEndgameBosses();
    }

    private static void CheckSharedSeal()
    {
        var runtime = AvatarRuntime.Current!;
        var previousRun = ToranCampaign.Current;
        var previousSeed = runtime.CampaignSeed;
        var game = OldSrcBase.game_work;
        var previousFlags = game.tmpEventFlagS;
        try
        {
            string seed = Enumerable.Range(0, 128).Select(i => "guarded-share-" + i).First(candidate =>
            {
                var extra = LiberationSealPlan.ExtraChest(candidate);
                return new LiberationSealPlan(candidate, false, SealTravel.Progressive).Chests
                    .Any(s => s.Bank == extra.FlagIndex && s.Mask == extra.FlagMask);
            });
            runtime.CampaignSeed = seed;
            var run = ToranCampaign.Current = new() { Seals = new(seed, false, SealTravel.Progressive) };
            var chest = LiberationSealPlan.ExtraChest(seed);
            int stars = run.Seals.Chests.Single(s => s.Bank == chest.FlagIndex && s.Mask == chest.FlagMask).Stars;
            game.tmpEventFlagS = new Il2CppStructArray<byte>(previousFlags.Count);
            run.WinSeal(stars, chest);
            run.WinSeal(stars, chest);
            if (!LiberationSealPlan.Has(run.SealMask, stars) || (game.tmpEventFlagS[chest.FlagIndex] & chest.FlagMask) == 0 ||
                run.Receipts != 1 || run.ArrowReceipts.Single() != LiberationSealPlan.Name(stars) + " and 10 arrows")
                throw new InvalidOperationException("A guarded chest did not grant both rewards with exactly one arrow receipt.");
            run.ReleaseSoulEater();
        }
        finally
        {
            game.tmpEventFlagS = previousFlags;
            runtime.CampaignSeed = previousSeed;
            ToranCampaign.Current = previousRun;
        }
    }

    private static void CheckFortress()
    {
        foreach (bool withSeal in new[] { false, true })
        {
            var plan = Enumerable.Range(0, 32).Select(i => new LiberationSealPlan(
                FormattableString.Invariant($"fortress-{i}"), false, SealTravel.Free, fortressLayout: true))
                .First(candidate => (candidate.FortressSeal != 0) == withSeal);
            var run = ToranCampaign.Current = new() { Seals = plan };
            var game = OldSrcBase.game_work = new();
            var room = OldSrcBase.global_work.village_c.mapVillage;
            var original = room.opd_ext_patch;
            string seed = AvatarRuntime.Current!.CampaignSeed;
            int style = ToranEncounterPlan.FortressStyle(seed, plan.FortressSeal);
            var guardian = ToranEncounterPlan.Guardian(seed, style);
            SealGuardians.Update();
            var handle = (AsyncOperationHandle<VIL_BATTLE_SO>)Addressables.Handles["gsd1-classic-battle-" + guardian.Bank];
            handle.IsDone = true;
            handle.Status = AsyncOperationStatus.Succeeded;
            var bank = handle.Result = new VIL_BATTLE_SO
            {
                id = guardian.Bank,
                monster_data = new[] { new MONSTER_DATA_SO { id = guardian.Bank + "_monster_data_00" } },
                monster_party = new[] { new MONSTER_PARTY_DATA_SO { monster_kazu = 1, monster_code = new byte[] { 1, 0, 0, 0, 0, 0 } } }
            };
            var driver = new Event_c();
            game.battle_data = new() { battle_ground = bank };
            run.ChallengeFortress(driver);
            SealGuardians.Begin();
            LiberationEncounters.Victory = true;
            SealGuardians.Reward();
            if (run.FortressDefeated || room.opd_ext_patch != original)
                throw new InvalidOperationException("A stale battle owner could complete the fortress or strand its bank.");

            foreach (bool victory in new[] { false, true })
            {
                run.ChallengeFortress(driver);
                if (!driver.eventComTMP.ToArray().SequenceEqual(new byte[] { 71, 0, 253 }) || room.opd_ext_patch?[0] != bank)
                    throw new InvalidOperationException("The fortress could not start or retry its seeded bank.");
                game.battle_data = new() { battle_ground = bank };
                SealGuardians.Begin();
                LiberationEncounters.Victory = victory;
                SealGuardians.Reward();
                SealGuardians.Reward();
                SealGuardians.End();
                if (room.opd_ext_patch != original || run.FortressDefeated != victory ||
                    run.Receipts != (victory ? 1 : 0) || run.SealMask != (withSeal && victory ? 1 << (plan.FortressSeal - 1) : 0))
                    throw new InvalidOperationException("Defeat or repeated victory changed the fortress reward.");
            }
            run.ChallengeFortress(driver);
            if (!driver.eventComTMP.ToArray().SequenceEqual(new byte[] { 253 }) || room.opd_ext_patch != original)
                throw new InvalidOperationException("The fortress started again after victory.");
            ToranCampaign.Current = null;
            SealGuardians.Update();
        }
        Console.WriteLine("Pirates' Fortress battle ownership, defeat/retry, victory, seal and rewardless dispatch replays passed.");
    }
}

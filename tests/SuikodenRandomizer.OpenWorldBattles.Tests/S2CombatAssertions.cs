using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using BepInEx;
using SuikodenRandomizer.Suikoden2Plugin;
using Hooks = SuikodenRandomizer.Suikoden2Plugin.Combat.S2CombatHooks;

internal static partial class S2CombatChecks
{
    private static JsonElement[] Read(string file) =>
        File.ReadAllLines(file).Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();

    private static void Verify(string file, string seed, int hp)
    {
        var rows = Read(file);
        JsonElement[] Select(string kind) => rows.Where(x => x.GetProperty("kind").GetString() == kind)
            .Select(x => x.GetProperty("data")).ToArray();
        static int Number(JsonElement x, string key) => x.GetProperty(key).GetInt32();
        static string? Text(JsonElement x, string key) => x.GetProperty(key).GetString();
        Require(rows.All(x => Text(x, "battle") == Text(rows[0], "battle")) &&
            rows.Select(x => Number(x, "seq")).SequenceEqual(Enumerable.Range(1, rows.Length)) &&
            !File.ReadAllText(file).Contains(seed, StringComparison.Ordinal), "Sequence, identity or seed privacy.");
        var begin = Select("BEGIN").Single();
        Require(Text(begin, "source") == "vb08_00" && Number(begin, "row") == 8 &&
            Text(begin, "encounter") == "vi08_01" && Number(begin, "donorRow") == 16 &&
            Text(begin, "formation") == "regular" && begin.GetProperty("UsesProfileStats").GetBoolean(), "Incorrect formation.");
        var party = Select("PARTY").Single();
        Require(Text(party, "character") == "Luc" && Number(party, "role") == 21 && Number(party, "donor") == 53 &&
            Number(party, "weaponLevel") == 3 && party.GetProperty("runes")[1].GetInt32() == 4 &&
            party.GetProperty("items")[1].GetProperty("armor").GetBoolean() &&
            !party.GetProperty("items")[2].GetProperty("armor").GetBoolean(), "Loadout and role mapping.");
        var enemies = Select("ENEMY");
        Require(enemies.Length == 6 && enemies.Select(x => Text(x, "slot")).Distinct().Count() == 6 &&
            enemies.All(x => Number(x, "max") == hp && Number(x.GetProperty("local"), "level") == 3 &&
                Number(x.GetProperty("native").GetProperty("moves")[0], "power") == 310 &&
                Number(x.GetProperty("scaled").GetProperty("moves")[0], "power") == 18 &&
                Number(x.GetProperty("live").GetProperty("moves")[0], "power") == 18), "Independent duplicate enemy rows.");
        var roll = Select("ROLL")[0];
        Require(Number(roll, "margin") == -32 && Number(roll, "power") == 18 && Number(roll.GetProperty("defense"), "Def") == 50 &&
            Number(roll, "result") == 1 && !Select("CHECK")[0].GetProperty("hit").GetBoolean(), "One-point hit explanation.");
        var hits = Select("HIT");
        Require(Select("CRITICAL").Length == 2 && !hits[0].GetProperty("critical").GetBoolean() &&
            hits[2].GetProperty("critical").GetBoolean() && hits[3].GetProperty("critical").ValueKind == JsonValueKind.Null,
            "A critical check was lost or reused.");
        Require(hits.Length == 8 && Number(hits[0], "before") == 80 && Number(hits[0], "hp") == 79 &&
            Number(hits[0], "display") == 80 && Number(hits[0], "delta") == -1 &&
            Number(hits[0], "Calculation") == Number(rows.First(x => Text(x, "kind") == "ROLL"), "seq") &&
            Select("PLAYBACK").Length == 1 && Number(Select("PLAYBACK")[0], "amount") == 1 &&
            Number(Select("POPUP").Single(), "amount") == 1, "Playback double counted.");
        Require(Text(hits[1], "target") == "E2" && Number(hits[1], "returned") == 932 &&
            Number(hits[1], "delta") == -hp && hits[1].GetProperty("knockout").GetBoolean() &&
            Number(Select("AFFINITY").Single(), "adjusted") == 900 && Number(Select("ROLL")[1], "spellPower") == 900 &&
            Text(hits[2], "target") == "E1" && Number(hits[2], "before") == hp && Number(hits[2], "delta") == -24 &&
            Number(hits[3], "delta") == 0 && Number(hits[3], "requested") == 24, "Spell, critical, blocked damage or reused slot.");
        Require(Number(Select("HEAL").Single(), "delta") == 1 && Number(Select("HEAL").Single(), "returned") == 80 &&
            Number(Select("HP").Single(), "hp") == hp - 4 && Text(Select("DEATH").Single(), "target") == "E3", "Overheal, residual HP or death.");
        var xp = Select("XP");
        Require(Number(xp[0].GetProperty("awards")[0], "award") == 30 && Number(xp[1].GetProperty("awards")[0], "award") == 60 &&
            xp[0].GetProperty("awards")[0].GetProperty("credits").GetArrayLength() == 6 &&
            Number(Select("LOOT")[0], "potch") == 71 && Number(Select("LOOT")[1], "potch") == 213 &&
            Number(Select("PROGRESS")[0], "oldXp") == 950 && Number(Select("PROGRESS")[0], "newXp") == 10 &&
            Number(Select("PROGRESS")[1], "xp") == 10 && Number(Select("PROGRESS")[1], "level") == 9,
            "Native and adjusted rewards or level transition.");
        var end = Select("END").Single();
        Require(Text(end, "result") == "victory" &&
            end.GetProperty("remaining").EnumerateArray().Skip(1).All(x => Number(x, "hp") == 0), "Ending HP.");
    }

    private static void Boundaries(BattleManager manager, BATTLE_WORK work, Gsd2Runtime run, string file,
        BattleChapter chapter, BattlePlayerCharacter player, BattleMonsterCharacter foe, ACTION_DATA action)
    {
        work.pm_data[1].hp = 40;
        work.flg_table![7] = false;
        work.flg_table[2] = true;
        Hooks.Start.Postfix(manager);
        Hooks.Hit.Prefix(player, 1, out var pending);
        int length = Read(file).Length;
        Hooks.Hit.Prefix(player, -1, out var invalid);
        Hooks.Hit.Prefix(player, 7, out var beyond);
        Hooks.Hit.Prefix(new PM_DATA(), 1, out var foreign);
        Hooks.XpFinal.Postfix(manager, new BATTLE_WORK());
        Hooks.Destroy.Prefix(new BattleChapter());
        Require(invalid is null && beyond is null && foreign is null && Read(file).Length == length, "Bad owner or target.");
        ++run.ExecutionEpoch;
        Hooks.Hit.Postfix(action, 99, 0, 0, 99, pending);
        Require(Read(file)[^1].GetProperty("data").GetProperty("reason").GetString() == "ownership changed", "Stale battle accepted.");
        Hooks.Start.Postfix(manager);
        length = Read(file).Length;
        Hooks.Hit.Postfix(action, 99, 0, 0, 99, pending);
        Require(Read(file).Length == length, "Reused singleton inherited a hit.");
        SpecialChecks(player, foe, work, file);
        Hooks.Nonwin.Postfix(manager);
        Hooks.Destroy.Prefix(chapter);
        Require(Read(file)[^1].GetProperty("data").GetProperty("result").GetString() == "defeat", "Wrong ending.");
        Hooks.Start.Postfix(manager);
        run.CampaignSeed += "-changed";
        Hooks.EnemyRoll.Postfix(foe, 0, 0, 1);
        Require(Read(file)[^1].GetProperty("data").GetProperty("reason").GetString() == "ownership changed", "Changed binding retained.");
        using (var stream = new FileStream(file, FileMode.Append)) stream.SetLength(8 * 1024 * 1024);
        Hooks.Start.Postfix(manager);
        Hooks.Free.Prefix(manager);
        Require(new FileInfo(file + ".previous").Length == 8 * 1024 * 1024 && Read(file)[0].GetProperty("seq").GetInt32() == 1,
            "Rotation split a battle.");
        string previous = Paths.ConfigPath;
        Paths.ConfigPath = file;
        Hooks.Start.Postfix(manager);
        Hooks.Hit.Prefix(player, 1, out var disabled);
        Require(run.Warnings == 1 && disabled is null && work.pm_data[1].hp == 40, "File failure escaped or changed gameplay.");
        Paths.ConfigPath = previous;
        Hooks.Start.Postfix(manager);
        Hooks.Free.Prefix(manager);
        Require(Read(file).Count(x => x.GetProperty("kind").GetString() == "END") == 2, "No recovery on a later fight.");
    }

    private static void SpecialChecks(BattlePlayerCharacter player, BattleMonsterCharacter foe, BATTLE_WORK work, string file)
    {
        var move = work.monster_data?[7]?.attack_data[0] ?? throw new InvalidOperationException("Missing Knight move.");
        var flags = move.attack_zokusei;
        move.attack_zokusei = 1;
        Hooks.EnemyRoll.Postfix(foe, 0, 0, 2);
        move.attack_zokusei = flags;
        Hooks.PlayerCritical.Postfix(player, 1, true);
        Hooks.Hit.Prefix(foe, 0, out var afterForeign);
        Require(afterForeign.HasValue && afterForeign.Value.Calculation is null && afterForeign.Value.Critical is null,
            "Unrelated critical event leaked into another hit.");
        var spell = new MAGI_DATA { name = 17, eff_val = 51, atrb = 4 };
        Hooks.Backfire.Postfix(player, spell, 0, 8);
        Hooks.Special.Postfix(player, spell, 1, 52);
        Hooks.Combined.Postfix(player, 1, 1, 52, 61);
        var rolls = Read(file).Where(x => x.GetProperty("kind").GetString() == "ROLL").TakeLast(4)
            .Select(x => x.GetProperty("data")).ToArray();
        Require(rolls[0].GetProperty("margin").GetInt32() == 18 + foe.calc_para[1] - player.calc_para[3] &&
            !rolls[0].GetProperty("physical").GetBoolean() &&
            rolls[1].GetProperty("kind").GetString() == "backfire" && rolls[1].GetProperty("target").GetString() == "P1" &&
            rolls[2].GetProperty("kind").GetString() == "special" && rolls[2].GetProperty("spellPower").GetInt32() == 51 &&
            rolls[3].GetProperty("input").GetInt32() == 52 && rolls[3].GetProperty("result").GetInt32() == 61 &&
            rolls[3].GetProperty("physical").ValueKind == JsonValueKind.Null, "Spell and resistance calculations.");
    }
}

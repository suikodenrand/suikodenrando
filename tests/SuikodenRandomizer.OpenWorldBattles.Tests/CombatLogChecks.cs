using System;
using System.IO;
using System.Linq;
using SuikodenRandomizer.AvatarPlugin;

internal static partial class Program
{
    private static void CheckCombatLog(string folder, MONSTER_DATA_SO boss, string difficulty, int retry)
    {
        var previous = BattleBase.battle_work;
        var runtime = AvatarRuntime.Current!;
        string directory = Path.Combine(folder, "diagnostics");
        AvatarRuntime.Folder = directory;
        string path = Path.Combine(directory, "s1-combat.log");
        var party = Enumerable.Range(0, 8).Select(i => new PM_DATA
        {
            hp = i == 7 ? boss.hp : 120,
            max_hp = i == 7 ? boss.hp : (ushort)150
        }).ToArray();
        var work = BattleBase.battle_work = new BattleWork
        {
            battle_kaisuu = 1,
            player_kazu = 6,
            monster_kazu = 1,
            pm_kazu = 7,
            pm_data = party,
            b_chara = Enumerable.Range(0, 8).Select(_ => new ActorView { chara_id = 1 }).ToArray(),
            battle_chara_no = 1
        };
        byte[] roles = { 0, 8, 2, 32, 35, 3, 1 };
        int[] donors = { 0, 102, 14, 18, 54, 29, 91 };
        for (int i = 1; i <= 6; i++) runtime.Donors[roles[i]] = donors[i];
        runtime.StoryRunes.Equipped = 24;
        if (retry != 0) (roles[1], roles[3]) = (roles[3], roles[1]);
        work.p_battle_data = Enumerable.Range(0, 7).Select(_ => new P_BATTLE_DATA()).ToArray();
        for (int i = 1; i <= 6; i++)
        {
            var player = work.p_battle_data[i].player_data;
            player.chara_id = roles[i];
            var fighter = player.player_base;
            fighter.chara_no = roles[i];
            fighter.level = 20;
            fighter.exp = 372;
            fighter.noryoku = new(new byte[] { 42, 31, 25, 36, 39, 50 });
            fighter.magic_point = new(new byte[] { 0, 4, 3, 2, 1 });
            fighter.buki_data.buki_id = 7;
            fighter.buki_data.level = 9;
            fighter.buki_data.monsyo[1] = 2;
            fighter.monsyo_data.monsyo_id = (byte)(roles[i] == 8 ? 1 : 3);
            party[i].noryoku = new(new ushort[] { 46, 31, 29, 36, 39, 50, 104, (ushort)(60 + i + retry * 12) });
            party[i].kougeki_position = (byte)i;
        }
        var lead = work.p_battle_data[retry == 0 ? 1 : 3].player_data.player_base;
        lead.item = new PLAYER_ITEM[]
        {
            new() { item_id = 15, soubi = 2 }, new() { item_id = 2, soubi = 0 },
            new() { item_id = 1, soubi = 0x81 }, new() { item_id = 29, soubi = 4 },
            new() { item_id = 35, soubi = 5 }, new() { item_id = 999, soubi = 3 }
        };
        lead.item_kazu = (byte)(retry == 0 ? 5 : 6);
        var late = work.p_battle_data[6].player_data;
        work.p_battle_data[6].player_data = null!;
        if (retry != 0) work.p_battle_data[4].player_data.player_base.item_kazu = 10;
        void Hit(int slot, int raw, short applied)
        {
            int hp = party[slot].hp;
            S1HitEvents.Prefix(slot, out int before);
            Check(before == party[slot].damage, "Missing pre-hit state");
            party[slot].damage += applied;
            int pending = party[slot].damage;
            S1HitEvents.Postfix(slot, raw, before, true);
            Check(party[slot].hp == hp && party[slot].damage == pending, "Recorder mutated battle");
        }
        void Apply()
        {
            foreach (var actor in party.Skip(1))
            {
                actor.hp = Math.Clamp(actor.hp - actor.damage, 0, (int)actor.max_hp);
                actor.damage = 0;
            }
            S1HitTotals.Postfix();
        }
        try
        {
            var prior = File.Exists(path) ? File.ReadAllText(path) : "";
            runtime.IsAdmitted = false;
            S1HitTotals.Postfix();
            runtime.IsAdmitted = true;
            runtime.IsFixedRoster = true;
            S1HitTotals.Postfix();
            runtime.IsFixedRoster = false;
            runtime.CampaignSeed = "wrong";
            S1HitTotals.Postfix();
            runtime.CampaignSeed = "179";
            Check((File.Exists(path) ? File.ReadAllText(path) : "") == prior, "Recorded unowned battle");
            if (difficulty == "Expert" && retry == 1)
            {
                AvatarRuntime.Folder = Path.Combine(folder, "blocked");
                File.WriteAllText(AvatarRuntime.Folder, "This is a file");
                S1HitTotals.Postfix();
                S1HitEvents.Prefix(7, out int skipped);
                Check(skipped == int.MinValue && party[7].hp == boss.hp, "Recorder failure affected battle");
                Console.WriteLine("PASS S1 journal I/O failure disabled only the recorder");
                return;
            }
            S1HitTotals.Postfix();
            Check(File.ReadAllText(path)[prior.Length..].Split('\n').Count(x => x.Contains(" PARTY P")) == 5,
                "Expected five initialized members on the first frame");
            work.p_battle_data[6].player_data = late;
            if (retry != 0) late.chara_id = 8;
            S1HitEvents.Prefix(13, out int invalid);
            Check(invalid == int.MinValue, "Out-of-range target");
            S1HitEvents.Prefix(7, out int ignored);
            S1HitEvents.Postfix(7, 700, ignored, false);
            Hit(7, 64, 64);
            Hit(7, 46, 46);
            Apply();
            work.battle_chara_no = 7;
            for (int i = 1; i <= 6; i++) Hit(i, 80, 80);
            Apply();
            work.battle_kaisuu++;
            work.battle_chara_no = 1;
            Hit(1, -500, -110);
            Apply();
            Hit(1, -500, 0);
            Apply();
            work.battle_chara_no = 7;
            Hit(2, 200, 200);
            Apply();
            party[7].hp += 15;
            S1HitTotals.Postfix();
            S1HitEnd.Prefix();
            string text = File.ReadAllText(path)[prior.Length..];
            S1HitTotals.Postfix();
            S1HitEnd.Prefix();
            Check(File.ReadAllText(path) == prior + text, "Late duplicate event");
            string[] lines = text.Split('\n');
            Check(lines.Count(x => x.Contains("BEGIN ")) == 1 && lines.Count(x => x.Contains(" HIT #")) == 9 &&
                text.Contains("level=30 tier=Veteran STR=172 MAG=119") &&
                text.Contains($"HP E1 {boss.hp}->{boss.hp - 110}/{boss.hp} change=-110 events=2") &&
                lines.Count(x => x.Contains("acting=E1") && x.Contains("queued=80")) == 6 &&
                text.Contains("HEAL #9") && text.Contains("requested=-500 queued=-110") &&
                text.Contains("ZERO #10") && text.Contains("HP P2 40->0/150 change=-40 events=1 KO") &&
                text.Contains("change=+15 events=0") && text.Contains($"END remaining E1={boss.hp - 95}"),
                "Combat log did not reconcile " + text);
            var members = lines.Where(x => x.Contains(" PARTY P")).ToArray();
            Check(members.Length == 6 && lines.TakeWhile(x => !x.Contains(" HIT #")).Count(x => x.Contains(" PARTY P")) == 6,
                "Expected exactly one opening snapshot per member before first damage");
            for (int i = 1; i <= 6; i++)
            {
                string member = members.Single(x => x.Contains($" PARTY P{i} "));
                Check(member.Contains($"position={i} status=0x0000 STR=46 DEX=31 PROT=29 SPD=36 MAG=39 LCK=50 ATK=104 DEF={60 + i + retry * 12}"),
                    "Incorrect live stats " + member);
                if (i == 6 && retry != 0)
                {
                    Check(member.Contains("identity=unavailable") && member.Contains("equipment=unavailable") &&
                        !member.Contains("fighter="), "Misattributed an unmatched player");
                    continue;
                }
                Check(member.Contains($"role={roles[i]} donor={runtime.Donors[roles[i]]} ") &&
                    member.Contains("level=20 exp=372") &&
                    member.Contains("baseSTR=42 baseDEX=31 basePROT=25 baseSPD=36 baseMAG=39 baseLCK=50 MP=4/3/2/1") &&
                    member.Contains("weaponId=7 weaponLevel=9 weaponRunes=0,2,0,0,0,0"), "Incorrect member " + member);
            }
            Check(members[0].Contains(retry == 0 ? "fighter=\"Lester\"" : "fighter=\"Fukien\""), "Reorder");
            var hero = members.Single(x => x.Contains("extraRune="));
            Check(hero.Contains("role=8 donor=102") && hero.Contains("rune=\"1:Soul Eater\"") &&
                hero.Contains("extraRune=\"24:Champion's Rune\"") && hero.Contains("head=\"1:Bandana\"[locked] body=\"15:Leather Armor\"") &&
                hero.Contains("accessory1=\"29:") && hero.Contains("accessory2=\"35:") &&
                hero.Contains(retry == 0 ? "shield=none" : "shield=\"999:unknown\"") && !hero.Contains("Headband") &&
                lead.item[2].soubi == 0x81 && lead.magic_point[1] == 4, "Equipment " + hero);
            Check(members[3].Contains(retry == 0 ? "head=none body=none" : "equipment=unavailable"), "Equipment bounds");
            Console.WriteLine($"PASS S1 party snapshot {difficulty} retry={retry}, six slots, early and delayed data, equipped items, stats, runes");
            Console.WriteLine($"PASS S1 hit log {difficulty} retry={retry}, seed 179. Two strikes, six targets, heal, zero, KO, direct HP, final HP, ownership");
            if (difficulty == "Original" && retry == 0) Console.WriteLine(text);
        }
        finally
        {
            runtime.Donors.Clear();
            runtime.StoryRunes.Equipped = 0;
            AvatarRuntime.Folder = "";
            BattleBase.battle_work = previous;
        }
    }
}

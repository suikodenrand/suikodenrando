extern alias GSD2;

using System;
using System.IO;
using System.Text;
using System.Text.Json;
using BepInEx;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.Suikoden2Plugin.Combat;

// This recorder never owns a Unity object, modifies combat, calls RNG or reads a save.
// Native wrappers stay on the stack of the callback that supplied them.
internal sealed partial class S2BattleLog
{
    private const int MaxBytes = 8 * 1024 * 1024;
    private const int MaxEvents = 16384;
    private static S2BattleLog? _active;
    private readonly Gsd2Runtime _run;
    private readonly OpenWorldOptions _rules;
    private readonly long _epoch;
    private readonly string _seed;
    private readonly IntPtr _manager, _work, _system, _bank, _chapter;
    private readonly int _players;
    private readonly string _file;
    private readonly string _id = Guid.NewGuid().ToString("N");
    private readonly StringBuilder _pending = new();
    private int _round, _seq, _bytes;
    private bool _limited;
    private string _outcome = "unknown";

    private S2BattleLog(Gsd2Runtime run, GSD2.BattleManager manager, GSD2.BATTLE_WORK work,
        GSD2.SYS_WORK system, GSD2.BATTLE_DATA bank)
    {
        _run = run;
        _rules = run.CampaignRules;
        _epoch = run.ExecutionEpoch;
        _seed = run.CampaignSeed;
        _manager = manager.Pointer;
        _work = work.Pointer;
        _system = system.Pointer;
        _bank = bank.Pointer;
        _players = work.player_kazu;
        _round = work.battle_kaisuu;
        var origin = Gsd2StoryEncounters.CombatOrigin(bank);
        _chapter = origin.Chapter;

        var folder = Path.Combine(Paths.ConfigPath, "SuikodenRandomizer");
        Directory.CreateDirectory(folder);
        _file = Path.Combine(folder, "s2-combat.log");
        if (File.Exists(_file) && new FileInfo(_file).Length >= MaxBytes)
            File.Move(_file, _file + ".previous", true);

        Write("BEGIN", new
        {
            schema = 1,
            version = typeof(S2BattleLog).Assembly.GetName().Version?.ToString(),
            source = origin.Local.id,
            formation = origin.Local.id?.StartsWith("boss_", StringComparison.Ordinal) == true ? "boss" :
                origin.Local.id is { Length: > 0 } key && Gsd2EncounterPlan.IsRegularBank(key) ? "regular" : "other",
            row = work.monster_party_index - 1,
            encounter = bank.id,
            donorRow = origin.DonorRow,
            players = _players,
            enemies = work.monster_kazu,
            difficulty = _rules.Difficulty.ToString(),
            _rules.UsesProfileStats,
            _rules.ShuffleEnemies,
            _rules.ShuffleBosses,
            _rules.ShuffleEnemyStats,
            _rules.ShuffleBossStats,
            enemyVariants = _rules.Variants(false),
            bossVariants = _rules.Variants(true),
            enemyRange = _rules.UsesProfileStats ? null : _rules.EnemyDifficulty?.Serialize(),
            bossRange = _rules.UsesProfileStats ? null : _rules.BossDifficulty?.Serialize(),
            _rules.WiderStats,
            _rules.MixedFormations,
            _rules.GraduatedExperience,
            _rules.ScalesEndgameBosses,
            _rules.ExperienceMultiplier,
            _rules.PotchMultiplier,
            extras = _rules.Extras.ToString(),
            median = Gsd2StoryEncounters.ExperiencePartyLevel
        });
    }

    private void Write(string kind, object data)
    {
        if (_limited && kind != "END") return;
        if (kind != "END" && (_seq >= MaxEvents || _bytes >= MaxBytes))
        {
            _limited = true;
            kind = "LIMIT";
            data = new { reason = "battle log budget reached" };
        }
        string line = JsonSerializer.Serialize(new { utc = DateTime.UtcNow, battle = _id, seq = ++_seq, round = _round, kind, data });
        _pending.AppendLine(line);
        _bytes += Encoding.UTF8.GetByteCount(line) + Environment.NewLine.Length;
    }

    private void Flush()
    {
        if (_pending.Length == 0) return;
        File.AppendAllText(_file, _pending.ToString());
        _pending.Clear();
    }

    private static void Failed(Exception error)
    {
        _active = null;
        // The diagnostic channel itself may be unavailable. Never propagate that into a game callback.
        try { Gsd2Runtime.Current?.Trace("S2 combat log stopped for this battle (" + error.GetType().Name + ")."); }
        catch (Exception) { }
    }

    private static void Finish(string reason)
    {
        if (_active is not { } log) return;
        _active = null;
        log.Write("END", new { reason, result = log._outcome, limited = log._limited, remaining = log._limited ? null : log.Remaining() });
        log.Flush();
    }

    private static bool Valid(GSD2.BATTLE_WORK work) =>
        work.player_kazu is >= 1 and <= 6 && work.monster_kazu is >= 1 and <= 6 &&
        work.pm_kazu == work.player_kazu + work.monster_kazu &&
        work.pm_data is { } rows && rows.Count >= work.pm_kazu;

    internal static void Start(GSD2.BattleManager manager)
    {
        try
        {
            Finish("next battle");
            if (Gsd2Runtime.Current is not { IsAdmitted: true, Profile.Mode: "Shuffle" } run ||
                manager.battle_work is not { } work || !Valid(work) ||
                GSD2.OldSrcBase.game_work?.sys_work is not { battle_data: { } bank } sys) return;
            var log = _active = new S2BattleLog(run, manager, work, sys, bank);
            log.Scan(work, "start");
            log.Flush();
        }
        catch (Exception error) { Failed(error); }
    }

    internal static void Destroy(GSD2.BattleChapter chapter)
    {
        try
        {
            if (_active is { } log && (log._chapter == IntPtr.Zero || log._chapter == chapter.Pointer))
                Finish("chapter ended");
        }
        catch (Exception error) { Failed(error); }
    }

    // Recheck the owner on every game event. A menu load can reuse the very same
    // battle singleton or slots in an entirely different campaign.
    private static void Record(Action<S2BattleLog, GSD2.BATTLE_WORK> action,
        GSD2.BattleManager? owner = null, GSD2.BATTLE_WORK? supplied = null, bool allowLimited = false)
    {
        if (_active is not { } log || log._limited && !allowLimited) return;
        try
        {
            if (!ReferenceEquals(Gsd2Runtime.Current, log._run) || !log._run.IsAdmitted ||
                log._run.ExecutionEpoch != log._epoch || log._run.Profile.Mode != "Shuffle" ||
                log._run.CampaignSeed != log._seed || !ReferenceEquals(log._run.CampaignRules, log._rules) ||
                GSD2.OldSrcBase.game_work?.sys_work is not { } sys || sys.Pointer != log._system ||
                sys.battle_data?.Pointer != log._bank)
            {
                Finish("ownership changed");
                return;
            }
            if ((owner ?? GSD2.BattleManager.Instance) is not { } manager || manager.Pointer != log._manager ||
                manager.battle_work is not { } work || work.Pointer != log._work ||
                supplied is not null && supplied.Pointer != log._work) return;
            if (work.player_kazu != log._players || !Valid(work)) return;
            log._round = work.battle_kaisuu;
            action(log, work);
            log.Flush();
        }
        catch (Exception error) { Failed(error); }
    }

    internal static void Checkpoint(GSD2.BattleManager manager, string stage) => Record((log, work) =>
    {
        log.Scan(work, stage);
        if (stage == "round") log.Write("ROUND", new { remaining = log.Remaining() });
        if (stage is "win" or "nonwin")
        {
            var flags = work.flg_table;
            int? Flag(int i) => flags is not null && i < flags.Count ? Convert.ToInt32(flags[i]) : null;
            log._outcome = stage == "win" ? "victory" : Flag(2) == 1 ? "defeat" : Flag(1) == 1 ? "exit" : "nonwin";
            log.Write("OUTCOME", new { result = log._outcome, exit = Flag(1), defeat = Flag(2), victory = Flag(7) });
        }
        if (stage == "free") Finish("battle released");
    }, manager, allowLimited: stage is "win" or "nonwin" or "free");
}

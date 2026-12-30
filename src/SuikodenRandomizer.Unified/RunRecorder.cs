extern alias GSD1;
extern alias GSD2;

using System;
using System.Diagnostics;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using StarsOfDestiny.Diagnostics;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Shared;
using SuikodenRandomizer.Suikoden2Plugin;

namespace SuikodenRandomizer.Unified;

// Keep evidence even if the launcher exits before the game or the next boot
// truncates LogOutput.log. Never call an engine from a logging callback.
internal sealed class RunRecorder : ILogListener
{
    private static readonly object Gate = new();
    private static RunEvidence? _run;
    private static string _directory = "";
    private static long _started, _next;
    private static int _pid;
    private static bool _dirty;

    internal static void Start()
    {
        try
        {
            using var process = Process.GetCurrentProcess();
            _started = process.StartTime.ToUniversalTime().ToFileTimeUtc();
            _pid = process.Id;
            _directory = Path.Combine(Paths.BepInExRootPath, RunEvidence.DirectoryName);
            lock (Gate) Begin(0, "Startup");
            Logger.Listeners.Add(new RunRecorder());
            AppDomain.CurrentDomain.ProcessExit += (_, _) => Close();
        }
        catch { _run = null; }
    }

    private static void FlushLoader()
    {
        try
        {
            foreach (var listener in Logger.Listeners)
                if (listener is DiskLogListener disk) disk.LogWriter?.Flush();
        }
        catch { }
    }

    private static void Begin(int game, string action)
    {
        if (_run != null) Finish();
        _run = new RunEvidence
        {
            Game = game,
            Mode = game == 0 ? "Startup" : "Unknown",
            Pid = _pid,
            ProcessStart = _started,
            Build = UnifiedPlugin.Version + " / " + typeof(UnifiedPlugin).Module.ModuleVersionId.ToString("N"),
            Action = action
        };
        RunEvidence.Add(_run.Loader, "Randomizer loaded");
        try
        {
            UnifiedPlugin.HostLog.LogInfo("SOD run " + _run.Id);
            FlushLoader();
            RunSnapshot.Mark(Paths.BepInExRootPath, _run);
        }
        catch { }
        Save();
    }

    // Claim the attempt before any save lookup or native restoration. Until we
    // actually decode its profile, a failed load has no known seed or settings.
    internal static string? Open(int game, bool loading)
    {
        try
        {
            lock (Gate)
            {
                if (_run == null || game != (int)UnifiedPlugin.Router.CurrentGame) return null;
                Begin(game, loading ? "Loading save" : "Starting game");
                return _run.Id;
            }
        }
        catch { }
        return null;
    }

    internal static void Identify(string? id, string mode, string seed)
    {
        lock (Gate)
        {
            if (_run == null || _run.Id != id || _run.Seed != null) return;
            _run.IdentifyCampaign(mode, seed);
            Save();
        }
    }

    internal static void Settings(string? id, OpenWorldOptions options, string details)
    {
        lock (Gate)
        {
            if (_run == null || _run.Id != id || _run.Seed == null) return;
            _run.CaptureSettings(options.RecruitmentMode == OpenWorldRecruitmentMode.Nuzlocke, Options(options) + details);
            Save();
        }
    }

    internal static void Failed(string? id)
    {
        lock (Gate)
        {
            if (_run == null || _run.Id != id || _run.Fatal) return;
            _run.Fatal = true;
            RunEvidence.Add(_run.Loader, "Engine fault");
            Save();
        }
    }

    internal static void End(string? id)
    {
        lock (Gate)
            if (_run != null && _run.Id == id) Begin(0, "Startup");
    }

    internal static void OwnershipChanged()
    {
        lock (Gate)
            if (_run is { Game: > 0 }) Begin(0, "Startup");
    }

    private static void Save()
    {
        try { _run?.Save(_directory); _dirty = false; }
        catch { _dirty = true; }
    }

    private static void Finish()
    {
        if (_run == null) return;
        FlushLoader();
        if (_run.Game != 0 || _run.Severe)
            RunSnapshot.Preserve(Paths.BepInExRootPath, _directory, _run);
        _run.Closed = true;
        Save();
    }

    private static void Close()
    {
        lock (Gate)
        {
            Finish();
            _run = null;
        }
    }

    internal static void Fault(Exception error)
    {
        lock (Gate)
        {
            if (_run == null) return;
            _run.Fatal = true;
            RunEvidence.Add(_run.Loader, "Engine disabled");
            Save();
        }
    }

    public void Dispose() => Close();

    public LogLevel LogLevelFilter => LogLevel.All;

    public void LogEvent(object sender, LogEventArgs e)
    {
        try
        {
            bool fatal = (e.Level & LogLevel.Fatal) != 0;
            bool error = fatal || (e.Level & LogLevel.Error) != 0;
            bool own = e.Source.SourceName.StartsWith("Stars of Destiny", StringComparison.Ordinal);
            if (!error && !own) return;
            string message = e.Data as string ?? (error ? e.Data?.ToString() : null) ?? "";
            lock (Gate)
            {
                if (_run == null) return;
                if (e.Source.SourceName == "Stars of Destiny - Suikoden I" && _run.Game == 2 ||
                    e.Source.SourceName == "Stars of Destiny - Suikoden II" && _run.Game == 1) return;
                bool changed = _run.Observe(message, error, fatal, own);
                if (changed)
                {
                    _dirty = true;
                    // Repeated per-frame errors must not flood disk or Unity.
                    if (fatal || _run.Occurrences <= 4 || (_run.Occurrences & (_run.Occurrences - 1)) == 0) Save();
                }
                if (!own || error) return;
                string? action = message.Contains("TREASURE", StringComparison.OrdinalIgnoreCase) ? "Treasure" :
                    message.Contains("BATTLE", StringComparison.OrdinalIgnoreCase) ? "Battle" :
                    message.Contains("RECRUIT", StringComparison.OrdinalIgnoreCase) ? "Recruitment" :
                    message.Contains("RESTORED", StringComparison.OrdinalIgnoreCase) ? "Restored save" :
                    message.Contains("NEW GAME", StringComparison.OrdinalIgnoreCase) ? "New game" :
                    message.Contains("SAVE", StringComparison.OrdinalIgnoreCase) ? "Save" : null;
                if (action == null || _run.Action == action) return;
                _run.Action = action;
                RunEvidence.Add(_run.Shuffler, action);
                _dirty = true;
            }
        }
        // Logging a recorder error here would call this listener again.
        catch { }
    }

    internal static void Tick()
    {
        try
        {
            if (_run is not { } active || Environment.TickCount64 < _next) return;
            _next = Environment.TickCount64 + 750;
            var current = UnifiedPlugin.Router.CurrentGame;
            var one = AvatarRuntime.Current;
            var two = Gsd2Runtime.Current;
            string id = active.Id;
            string room = "";
            if (active.Seed != null && current == ActiveGame.Gsd1 && one?.EvidenceId == id && one.IsAdmitted)
            {
                if (GSD1.OldSrcBase.global_work?.village_c?.fm_party_data is { } p)
                    room = $"{p.area_no}/{p.vil_no}/{p.map_no}";
            }
            if (active.Seed != null && current == ActiveGame.Gsd2 && two?.EvidenceId == id && two.IsAdmitted)
            {
                if (GSD2.OldSrcBase.sys_work?.mcon is { } p) room = $"{p.ano}/{p.vno}/{p.mno}";
            }
            lock (Gate)
            {
                if (_run == null || _run.Id != id) return;
                if (_run.UnityLogPath == null)
                {
                    RunSnapshot.MarkUnity(_run, UnityEngine.Application.consoleLogPath);
                    if (_run.UnityLogPath != null) _dirty = true;
                }
                if (room != "" && _run.Room != room)
                {
                    _run.Room = room;
                    RunEvidence.Add(_run.Shuffler, "Room " + room);
                    _dirty = true;
                }
                if (_dirty) Save();
            }
        }
        catch { }
    }

    private static string Options(OpenWorldOptions o) =>
        $"{o.RecruitmentMode}, {o.Difficulty}, XP={o.ExperienceMultiplier}, potch={o.PotchMultiplier}, " +
        $"adaptive enemy={o.EnemyDifficulty?.Adaptive}, boss={o.BossDifficulty?.Adaptive}, " +
        $"features={o.Features}, extras={o.Extras}, variety={o.Variety}";
}

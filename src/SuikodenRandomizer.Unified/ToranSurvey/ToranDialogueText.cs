using StarsOfDestiny.Dialogue;
using SuikodenRandomizer.Core.Discovery;
using System;
using System.Collections.Generic;
using System.IO;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranDialogueText
{
    private static IReadOnlyDictionary<string, string> _lines = new Dictionary<string, string>();
    private static readonly Dictionary<int, string[]> Invitations = new();

    // Load once per campaign. Never touch disk while the native message window
    // is drawing or let a malformed edit prevent a save from loading.
    internal static void LoadProfile(string loader, Action<string> trace)
    {
        Invitations.Clear();
        _lines = new Dictionary<string, string>();
        try
        {
            string path = Path.GetFullPath(Path.Combine(loader, "..", OpenWorldDialogue.FileName));
            _lines = OpenWorldDialogue.Load(path);
            if (_lines.Count != 0) trace($"OPEN WORLD loaded {_lines.Count} custom dialogue entries from {path}.");
        }
        catch (Exception error) { trace("OPEN WORLD using default dialogue. " + error.Message); }
    }

    internal static string Read(string key) => OpenWorldDialogue.Get(_lines, key);

    internal static string[] RecruitSections(ToranCampaign run, int role)
    {
        int id = run.Runtime.MapDisplayId(role);
        if (Invitations.TryGetValue(id, out var sections)) return sections;
        string key = $"recruit.{id}";
        string text = OpenWorldDialogue.Get(_lines, key, "May I join you?");
        return Invitations[id] = Sections(OpenWorldDialogue.NativeMessage(key, text));
    }

    // SetEventMsgBuff has a 481-unit buffer in the smaller native layout.
    // Chain complete windows, leaving headroom for the game's control codes.
    // Never cut through a line, a surrogate pair, or an authored page break.
    internal static string[] Sections(string message)
    {
        const int maxLength = 400;
        if (message.Length <= maxLength) return new[] { message };
        var sections = new List<string>();
        int start = 0;
        while (message.Length - start > maxLength)
        {
            int separator = message.LastIndexOf('\u2228', start + maxLength, maxLength);
            if (separator < 0) throw new InvalidDataException("An unbroken dialogue page exceeded the native window.");
            sections.Add(message.Substring(start, separator - start));
            start = separator + 1;
        }
        sections.Add(message.Substring(start));
        return sections.ToArray();
    }

    // Repeat only the native speech portion. Each intermediate close waits
    // for the window before opening the next one. The final script retains
    // its original choice, reward, and termination instructions exactly once.
    internal static byte[] Chain(byte[] script, int speechLength, int sections)
    {
        if (sections == 1) return script;
        int stride = speechLength + 1;
        int extra = checked((sections - 1) * stride);
        var commands = new byte[extra + script.Length];
        for (int i = 0; i < extra; i += stride)
        {
            Array.Copy(script, 0, commands, i, speechLength);
            commands[i + speechLength] = 70; // EVENTWWAIT
        }
        script.CopyTo(commands, extra);
        return commands;
    }

    internal static string RecruitAnswers() => Read("choice.recruit") + "\u2220" + Read("choice.decline");

    internal static string RecruitJoined(ToranCampaign run, int role) =>
        OpenWorldDialogue.Get(_lines, $"joined.{run.Runtime.MapDisplayId(role)}", "has joined your group!");

    internal static string Seal(int stars, string source) =>
        Read($"seal.{stars}.{source}").Replace("{seal}", LiberationSealPlan.Name(stars));

    internal static string Pickup(string contents)
    {
        if (contents == "10 arrows") return Read("arrows.chest");
        for (int stars = 1; stars <= 7; stars++)
        {
            string name = LiberationSealPlan.Name(stars);
            if (contents == name) return Seal(stars, "chest");
            if (contents == name + " and 10 arrows" &&
                (_lines.ContainsKey($"seal.{stars}.chest") || _lines.ContainsKey("arrows.chest")))
                return Seal(stars, "chest") + "\n" + Read("arrows.chest");
        }
        return "Found " + contents + ".";
    }

    internal static string Fountain(string key, int count) =>
        OpenWorldDialogue.NativeMessage(key, Read(key).Replace("{count}", count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
}

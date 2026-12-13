using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using StarsOfDestiny.Liberation;
using static SuikodenRandomizer.AvatarPlugin.ToranLiberationSites;

namespace SuikodenRandomizer.AvatarPlugin;

// Select intact dialogue windows, sounds and choices from the original VIL
// scripts. Read offsets only in the verified, unmodified asset. Never replay
// arbitrary ranges between selected lines (party order changes their widths).
internal static partial class ToranLiberationScenes
{
    internal enum Cue { Line, Sound, Choice, Click }
    internal sealed record Beat(Cue Kind, int Offset, int TextId = 0, string? Replacement = null);
    internal sealed record Scene(string Id, string Asset, int Room, int Row, int Length, string Hash, params Beat[] Beats);
    internal sealed record Edit(int Operand, int TextId, string Value);
    internal sealed record Cut(byte[] Commands, int End, Edit[] Edits, bool IncludesKasim)
    {
        internal bool IsCommit(int operand) => operand == End + 1 && Commands[End] == 84;
    }
    private static Beat Line(int offset, int id, string? text = null) => new(Cue.Line, offset, id, text);
    private static Beat Sound(int offset) => new(Cue.Sound, offset);
    private static Beat Choice(int offset) => new(Cue.Choice, offset);
    private static Beat Click(int offset) => new(Cue.Click, offset);

    internal static byte[] Clock(string route, byte[]? source)
    {
        // Lenankamp's original clock slide and stair sounds, followed by its
        // local room transfers. Skip SETPOINTP, which walks through the clock.
        if (route == "hideout")
        {
            if (source != null && source.AsSpan().SequenceEqual(new byte[]
                { 65, 164, 10, 10, 64, 254, 41, 53, 5, 16, 56, 8, 65, 97, 3, 1, 37, 9, 253, 253, 253, 253, 253 }))
                return source.Take(9).Concat(source.Skip(12)).ToArray();
            return new byte[] { 3, 1, 37, 9, 253 };
        }
        if (route != "inn") throw new ArgumentOutOfRangeException(nameof(route));
        return source != null && source.AsSpan().SequenceEqual(new byte[] { 65, 46, 3, 2, 56, 11, 253, 253, 253, 253, 253 })
            ? source : new byte[] { 3, 2, 56, 11, 253 };
    }

    internal static Scene? Original(Site site)
    {
        string id = site.Type == Kind.Painting ? "painting" + site.Picture : site.Id;
        if (site.Type == Kind.Travel) return null;
        return All.FirstOrDefault(s => s.Asset == site.Asset && s.Id == id &&
            (id != "orders" || s.Room == site.Room));
    }

    internal static Cut? Build(Site site, Session story, Func<int, int, byte[]?> original)
    {
        if (Original(site) is not { } scene || !story.IsAvailable(site.Id)) return null;
        bool surrender = site.Id == "warren" && story.Has("milich") && !story.Has("kasim");
        var code = new List<byte>();
        var edits = new List<Edit>();
        byte decline = 0;
        if (!Append(scene)) return null;
        if (surrender && !Append(All.Single(s => s.Asset == site.Asset && s.Id == "kasim"))) return null;

        // The interpreter waits for the last window to close. Only the accepted
        // branch reaches DUMMY. A declined choice skips over it to its own END.
        code.Add(70);
        int end = code.Count;
        code.Add(84);
        code.Add(253);
        if (decline != 0) { code.Add(decline); code.Add(253); }
        return new(code.ToArray(), end, edits.ToArray(), surrender);

        bool Append(Scene part)
        {
            var bytes = original(part.Room, part.Row);
            if (bytes == null || bytes.Length != part.Length || Convert.ToHexString(SHA256.HashData(bytes)) != part.Hash)
                return false;

            foreach (var beat in part.Beats)
            {
                int i = beat.Offset;
                switch (beat.Kind)
                {
                    case Cue.Sound:
                        if (bytes[i] != 65) return false;
                        code.AddRange(bytes.AsSpan(i, 2).ToArray());
                        continue;
                    case Cue.Choice:
                        // Original answer text, cursor, conditional and target.
                        if (decline != 0 || bytes[i] != 23 || bytes[i + 13] != 5 ||
                            bytes[i + 18] != 47 || bytes[i + 19] != 130 || bytes[i + 20] is not (251 or 252)) return false;
                        decline = bytes[i + 20];
                        code.AddRange(bytes.AsSpan(i, 21).ToArray());
                        code[^20] = 128;
                        continue;
                    case Cue.Click:
                        // The gallery's short delay, effect 239 and click box.
                        // The original move back and story flags are omitted.
                        if (bytes[i + 8] != 65 || bytes[i + 9] != 239 || bytes[i + 10] != 28) return false;
                        code.AddRange(bytes.AsSpan(i, 17).ToArray());
                        continue;
                }

                byte op = bytes[i];
                if (op is not (0 or 11 or 23)) return false;
                int msg = i + (op == 0 ? 6 : 2);
                if (bytes[msg] == 18) msg += 3; // Original portrait and speaker.
                if (bytes[msg] != 28) return false;
                int close = msg + 5;
                if (bytes[msg + 4] != 2 || bytes[close] != (op == 0 ? 1 : op + 1)) return false;
                int start = code.Count;
                code.AddRange(bytes.AsSpan(i, close - i + (op == 0 ? 2 : 1)).ToArray());
                // The scripted cast may be absent. Anchor on the player, as
                // native recruitment does, without changing the speaker.
                if (op != 0) code[start + 1] = 128;
                string? text = beat.Replacement;
                if (part.Id == "plans" && text != null && story.Data.RulesVersion == LiberationGenerator.LegacyVersion)
                    text = "I'll deliver these to Mose. To reach Kirov,∠have Gen fit the Engine at Rikon.";
                if (part.Id == "alliance" && beat == part.Beats[^1] && story.Data.Flight == "earned")
                    text = "Call on us when the fighting begins.∠Your airship awaits east of the fortress.";
                if (text != null) edits.Add(new(start + msg - i + 1, beat.TextId, text));
            }
            return true;
        }
    }
}

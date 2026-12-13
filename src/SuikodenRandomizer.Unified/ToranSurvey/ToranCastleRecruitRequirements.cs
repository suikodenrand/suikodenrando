extern alias GSD1;

using System;
using System.Linq;
using System.Security.Cryptography;
using SuikodenRandomizer.Core.Avatars;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranCastleRecruitRequirements
{
    private sealed record Gate(int Offset, string Condition);
    private sealed record Site(string Village, int Map, int Event, int Flags, int Image, int X, int Y,
        string Commands, Gate? Form, Gate? Placement);

    // These original grants and their preparatory encounters fall outside the
    // character shuffler's actor registry. Quest flags, dialogue and choice flow
    // remain on the original script, including rolls such as Clive's appearance.
    internal static void Apply(string village, int map, GSD1.EVENT_VL working, GSD1.EVENT_VL original)
    {
        if (original.Pointer == working.Pointer || working.eventDat is not { } room ||
            original.eventDat is not { } stock || room.Count != stock.Count) return;
        foreach (var site in Sites)
        {
            if (site.Village != village || site.Map != map || (uint)site.Event >= room.Count) continue;
            var source = stock[site.Event];
            var current = room[site.Event];
            if (source is null || current is null || source.flag1 != site.Flags || source.image != site.Image ||
                source.x != site.X || source.y != site.Y || source.eventCom is not { } commands ||
                Convert.ToHexString(SHA256.HashData(commands.ToArray())) != site.Commands) continue;
            if (Open(site.Form, current.eventForm, site.Village, site.Map, site.Event, ToranCampaign.Current?.Runtime.Profile) is { } form) current.eventForm = new(form);
            if (Open(site.Placement, current.eventPut) is { } placement) current.eventPut = new(placement);
        }
    }

    private static byte[]? Open(Gate? gate, Il2CppStructArray<byte>? bytes,
        string? village = null, int map = -1, int index = -1, AvatarShuffleProfile? profile = null)
    {
        if (gate is null || bytes is null || bytes.Count * 2 != gate.Condition.Length) return null;
        var original = bytes.ToArray();
        if (Convert.ToHexString(original) != gate.Condition) return null;
        original[gate.Offset + 2] = 0;
        if (profile is not null)
        {
            // Rubi's fallback dialogue must test the same Kirkis as success.
            // Moose requires the three actual smiths in the active party.
            // Meese checks the roster membership of the actual Maas. Only
            // this named quest operand changes; stored member flags do not.
            int[] operands = (village, map, index) switch
            {
                ("vb6", 12, 6) => new[] { 4 },
                ("vb6", 12, 7) => new[] { 1 },
                ("ve1", 4, 0) => new[] { 4, 6, 8 },
                ("vc2", 5, 2) => new[] { 4 },
                _ => Array.Empty<int>()
            };
            foreach (int operand in operands)
                original[operand] = ToranDiscoveryRecruit.ResolveIdentityRole(profile, original[operand]);
        }
        return original;
    }
}

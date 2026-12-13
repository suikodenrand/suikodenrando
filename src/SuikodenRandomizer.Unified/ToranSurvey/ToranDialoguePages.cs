extern alias GSD1;

using System;
using System.Collections.Generic;
using System.Linq;
using StarsOfDestiny.Dialogue;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed class ToranDialogueNotice(string text, bool arrows)
{
    internal string Text { get; } = text;
    internal bool Arrows { get; } = arrows;
    private bool _presented;

    internal bool TakeArrowPresentation()
    {
        if (!Arrows || _presented) return false;
        _presented = true;
        return true;
    }
}

internal sealed partial class ToranCampaign
{
    internal readonly Queue<ToranDialogueNotice> Dialogue = new();
    private (int Area, int Village, int Map, int X, int Y)? _lastPassage;

    internal void Notify(string message, bool arrows = false)
    {
        if (Dialogue.Any(notice => notice.Text == message && notice.Arrows == arrows)) return;
        Dialogue.Enqueue(new(message, arrows));
        Runtime.Trace("TORAN DISCOVERY " + message);
    }

    internal void NotifyAtPassage(string message)
    {
        var tile = PassageTile();
        if (tile.HasValue && _lastPassage == tile) return;
        _lastPassage = tile;
        Notify(message);
    }

    internal void ObservePassage()
    {
        if (_lastPassage.HasValue && _lastPassage != PassageTile()) _lastPassage = null;
    }

    private static (int, int, int, int, int)? PassageTile()
    {
        if (GSD1.OldSrcBase.game_work?.party_data is not { } party) return null;
        var world = GSD1.OldSrcBase.global_work;
        if (party.field_village_flag != 0)
        {
            // Collision runs repeatedly while a direction is held. Acknowledge
            // once, then let the player back away before another gate message.
            if (world?.fmain_c is not { } field) return null;
            return (party.area_no, -1, -1, field.map_offsetX, field.map_offsetY);
        }
        if (world?.village_c?.player is not { } player) return null;
        return (party.area_no, party.vil_no, party.map_no, player.map_x, player.map_y);
    }
}

internal static class ToranDialoguePages
{
    // S1's prefab has a separate TMP component per line. The renderer does
    // not carry words onto the next component automatically.
    internal static IEnumerable<string[]> Wrap(string message, int rows, Func<string, bool> fits) =>
        OpenWorldDialogue.Wrap(message, rows, fits);
}

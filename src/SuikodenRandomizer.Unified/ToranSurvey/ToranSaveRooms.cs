extern alias GSD1;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranSaveRooms
{
    // In the supported game's village scripts, STORE 7,255 followed by EVENT_END
    // opens the save screen. Checked at decoded instruction boundaries in all
    // 62 original save interactions, including both innkeepers and crystals.
    internal static bool Contains(GSD1.EVENT_VL room)
    {
        if (room.eventDat is not { } events) return false;
        foreach (var action in events)
        {
            if (action?.eventCom is not { } code) continue;
            for (int i = 0; i + 3 < code.Count; i++)
                if (code[i] == 0x43 && code[i + 1] == 7 && code[i + 2] == 255 && code[i + 3] == 0xfd) return true;
        }
        return false;
    }
}

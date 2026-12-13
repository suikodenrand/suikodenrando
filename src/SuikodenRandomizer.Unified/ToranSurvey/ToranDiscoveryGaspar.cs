extern alias GSD1;

using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System.Linq;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranDiscoveryGaspar
{
    // Tai Ho's original recruitment script enters the dice room at (22,15).
    // Gaspar's repeatable wager enters a separate square so that route keeps
    // its original opponent and victory conditions.
    private const byte DiceRoom = 8, DiceX = 22, DiceY = 16;
    private static readonly byte[] Stand = { 6, 255, 0, 6 };
    private static readonly byte[] Talk = { 5, 6 };
    private static readonly byte[] Never = { 7, 0, 0, 6 };

    // Native Kaku "Play / Don't play" choice and Gaspar's confirmation. Decline
    // jumps to FC/END. Accept enters the board without setting a recruitment flag.
    private static readonly byte[] Invite =
    {
        23, 128, 18, 1, 8, 28, 1, 2, 7, 5, 0, 2, 1, 24, 47, 130, 252,
        10, 10, 11, 2, 18, 0, 88, 28, 0, 2, 8, 2, 12, 70, 3, DiceRoom, DiceX, DiceY, 253, 252, 253
    };
    private static readonly byte[] BoardTrigger = { 11, 20, 24, 12, 13, 18, 6 };

    internal static void Prepare(GSD1.PARTY_DATA party, GSD1.EVENT_VL room, bool repeatGames)
    {
        var events = room.eventDat;
        if (party.map_no == 6 && events is { Count: 16 } &&
            events[12] is { flag1: 3, image: 88, x: 22, y: 13 } actor &&
            events[13] is { image: 88 } && events[14] is { image: 88 } && events[15] is { image: 88 })
        {
            actor.eventPut = new Il2CppStructArray<byte>(Stand);
            actor.eventForm = new Il2CppStructArray<byte>(Talk);
            actor.eventCom = repeatGames ? new Il2CppStructArray<byte>(Invite) : events[15].eventCom;
            for (int i = 13; i <= 15; i++)
                events[i].eventForm = new Il2CppStructArray<byte>(Never);
        }
        else if (repeatGames && party.map_no == DiceRoom && party.x == DiceX && party.y == DiceY && events is { Count: 2 })
        {
            // The dice setup takes two arguments: game mode and village-local message table.
            // Kaku's Gaspar script supplies table 4. The castle uses table 2, which
            // contains unrelated dialogue in Kaku and lacks the later dice messages.
            var wager = events[1].eventCom?.ToArray();
            if (wager is not [0x3d, 0x12, 3, 2, 2, _, 0x3d, 0x14, ..]) return;
            wager[4] = 0; // Repeatable wager. Keep Kaku's messages and return to its basement.
            events[0].eventForm = new Il2CppStructArray<byte>(BoardTrigger);
            events[0].eventCom = new Il2CppStructArray<byte>(wager);
            events[1].eventForm = new Il2CppStructArray<byte>(Never);
        }
    }
}

extern alias GSD1;

using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Core.Recording;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class ToranDiscoverySupport
{
    private static readonly byte[] Never = { 7, 0, 0, 6 };

    // Only hide the original, explicitly unrecruited placement of a support
    // character. Other actors and post-recruitment services retain their own
    // native conditions; Gaspar's optional game is prepared afterwards.
    internal static void RemoveWorldActors(string village, int map, GSD1.EVENT_VL working, GSD1.EVENT_VL original)
    {
        if (working.eventDat is not { } room || original.eventDat is not { } stock || room.Count != stock.Count) return;
        for (int i = 0; i < stock.Count; i++)
        {
            var source = stock[i];
            if (source is null || (source.flag1 & 1) == 0 || source.image >= CaptureCatalog.Characters.Count ||
                CaptureCatalog.Characters[source.image].SourceRole != "Non-Combat" ||
                !RequiresMissingMember(source.eventPut, source.image)) continue;
            room[i].eventPut = new Il2CppStructArray<byte>(Never);
            room[i].eventForm = new Il2CppStructArray<byte>(Never);
        }
        // These support members join during story scenes without a native
        // missing-member placement check. Match the original actor before
        // disabling the recruitment scene and leave unrelated services alone.
        DisableStory("vg1", 6, 0, 24, 23, 22);
        DisableStory("vd1", 5, 0, 34, 23, 18);
        DisableStory("vg3", 0, 1, 78, 34, 30);
        DisableStory("vb3", 9, 3, 30, 254, 254);
        DisableStory("vh1", 5, 1, 16, 23, 17);
        DisableStory("vh1", 13, 2, 35, 28, 20);
        DisableStory("vd7", 0, 25, 82, 255, 255);

        if (village == "vb1" && map == 5 && stock.Count == 27 &&
            stock[10] is { flag1: 3, image: 27, x: 13, y: 19 })
        {
            for (int i = 10; i <= 19; i++) Disable(i);
            if (stock[23] is { flag1: 3, image: 60, x: 13, y: 21 }) Disable(23);
        }
        return;

        void DisableStory(string asset, int floor, int index, int image, int x, int y)
        {
            if (village == asset && map == floor && index < stock.Count &&
                stock[index] is { flag1: 3 } actor && actor.image == image && actor.x == x && actor.y == y)
                Disable(index);
        }

        void Disable(int index)
        {
            room[index].eventForm = new Il2CppStructArray<byte>(Never);
            if (stock[index].eventPut is { Count: > 0 }) room[index].eventPut = new Il2CppStructArray<byte>(Never);
        }
    }

    private static bool RequiresMissingMember(Il2CppStructArray<byte>? conditions, int member)
    {
        if (conditions is null) return false;
        for (int i = 0; i < conditions.Count;)
        {
            int op = conditions[i];
            if (op == 6) return false;
            int width = op switch
            {
                3 or 5 or 26 => 1,
                4 or (>= 13 and <= 18) or (>= 21 and <= 25) => 2,
                1 or 2 or (>= 7 and <= 12) or 19 or 20 => 3,
                _ => 0
            };
            if (width == 0 || i + width > conditions.Count) return false;
            if (op == 17 && conditions[i + 1] == member) return true;
            i += width;
        }
        return false;
    }
}

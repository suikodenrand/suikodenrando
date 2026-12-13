using System;
using System.Linq;
using StarsOfDestiny.Liberation;

namespace SuikodenRandomizer.AvatarPlugin;

// Room numbers and event indices are the original VIL table indices. Actors
// retain their own art. Scenery uses native inclusive PX_NEW/PY_NEW rectangles
// and the game's mapped Decide button. Never bind a whole town to an action.
internal static class ToranLiberationSites
{
    internal enum Kind { Story, Battle, Travel, Painting }
    internal sealed record Site(string Asset, int Room, int Size, string Id, Kind Type, string Label,
        int Left, int Top, int Right, int Bottom, int Index = -1, int Image = 0, int Picture = 0)
    {
        internal bool Actor => Index >= 0;
        internal bool Contains(int x, int y) => x >= Left && x <= Right && y >= Top && y <= Bottom;
        internal bool Active(Session story)
        {
            if (Type == Kind.Travel) return ToranLiberationRoutes.From(Asset, Room, story).Any(r => r.Id == Id);
            if (Type == Kind.Battle) return story.IsAvailable(Id) || Id == "dragon" && story.NeedsPannu;
            return Actor || !story.Has(Id);
        }
        internal byte[] Condition() => Actor ? new byte[] { 5, 6 }
            : new byte[] { 11, (byte)Left, (byte)Right, 12, (byte)Top, (byte)Bottom, 3, 6 };
    }

    private static Site Talk(string asset, int room, int size, int index, int image, int x, int y, string id) =>
        new(asset, room, size, id, Kind.Story, "", x, y, x, y, index, image);
    private static Site Inspect(string asset, int room, int size, string id, string label, int x, int y, int right, int bottom) =>
        new(asset, room, size, id, Kind.Story, label, x, y, right, bottom);
    private static Site Fight(string asset, int room, int size, string id, string label, int x, int y, int right, int bottom) =>
        new(asset, room, size, id, Kind.Battle, label, x, y, right, bottom);
    private static Site Travel(string asset, int room, int size, string id, int x, int y, int right, int bottom) =>
        new(asset, room, size, id, Kind.Travel, "", x, y, right, bottom);
    private static Site Painting(int number, string name, int left, int right) =>
        new("ve3", 5, 10, "paintings", Kind.Painting, name, left, 12, right, 15, Picture: number);

    internal static readonly Site[] All =
    {
        // Varkas and Sydonia use the prisoner's actual two interaction spots.
        Talk("va2", 0, 46, 28, 12, 29, 9, "rockland"),
        Talk("va2", 0, 46, 29, 31, 36, 9, "rockland"),
        Inspect("vz2", 3, 8, "rockland", "Cut the prisoners' ropes", 51, 41, 59, 51),
        Travel("va3", 2, 30, "hideout", 53, 10, 59, 14),
        Inspect("vz3", 2, 6, "earring", "Look behind the clock", 53, 10, 59, 14),
        Travel("va3", 1, 42, "inn", 34, 7, 40, 11),
        Talk("va3", 1, 42, 4, 109, 10, 64, "earring"),
        Talk("vb1", 5, 27, 10, 27, 13, 19, "seika"),
        Talk("va5", 1, 16, 11, 22, 21, 22, "plans"),
        Inspect("vz5", 1, 3, "plans", "Leave the plans for Kage", 17, 19, 24, 26),
        Talk("va4", 11, 4, 1, 118, 23, 56, "astral"),
        Talk("vb3", 5, 16, 4, 30, 39, 17, "kirinji"),
        Talk("vb3", 2, 16, 3, 15, 24, 19, "kirinji"),
        Talk("vb6", 0, 10, 9, 148, 55, 14, "trail"),
        Inspect("vb6", 1, 5, "trail", "Read the scout's trail marks", 3, 21, 11, 44),
        Inspect("vc3", 32, 2, "cane", "Read the vault record", 19, 18, 27, 23),
        Talk("vc2", 9, 6, 1, 150, 31, 17, "cannon"),
        Talk("vd3", 0, 23, 5, 20, 48, 66, "engine"),
        Talk("vd4", 0, 9, 0, 7, 23, 18, "abduction"),
        Talk("vd1", 1, 6, 0, 45, 23, 13, "orders"),
        Talk("vd1", 5, 2, 0, 34, 23, 18, "orders"),
        Talk("vd5", 7, 27, 0, 7, 10, 68, "liukan"),
        Inspect("vd5", 7, 27, "liukan", "Unlock Liukan's cell", 5, 62, 15, 65),
        Talk("vd6", 0, 28, 0, 28, 24, 44, "milich"),
        Talk("vg3", 1, 9, 2, 5, 45, 18, "spears"),
        Talk("vg1", 6, 3, 0, 24, 23, 22, "fleet"),
        Talk("ve1", 0, 55, 10, 140, 40, 58, "village"),
        Inspect("ve2", 22, 11, "sword", "Examine the sword", 22, 35, 24, 37),
        Inspect("ve2", 23, 3, "sword", "Raise the Celestial Sword", 19, 16, 28, 27),
        Painting(4, "Peasant Girl", 50, 52),
        Painting(3, "Chestnut Tree", 42, 45),
        Painting(2, "Woman in the Early Afternoon", 31, 37),
        Painting(1, "King of the Night", 21, 26),
        Talk("vf1", 0, 14, 2, 50, 20, 21, "vincent"),
        Talk("vf1", 8, 17, 4, 7, 12, 45, "diagnosis"),
        Talk("vf3", 2, 27, 8, 7, 18, 21, "diagnosis"),
        Talk("vf3", 2, 27, 13, 77, 23, 20, "alliance"),
        Talk("vd7", 0, 28, 4, 42, 33, 12, "checkpoint"),
        Talk("vh1", 13, 6, 3, 37, 23, 12, "warren"),
        Inspect("vs1", 7, 4, "floodgate", "Turn the floodgate wheel", 17, 8, 22, 14),

        // Original battle thresholds. The castle dragon, Gide and the Hydra
        // retain their own native event drivers.
        Fight("vc3", 29, 3, "gigantes", "Challenge Gigantes", 37, 21, 45, 31),
        Fight("vc6", 13, 3, "dragon", "Challenge the Dragon", 25, 20, 37, 34),
        Talk("vc6", 14, 14, 4, 25, 9, 28, "kwanda") with { Type = Kind.Battle },
        Fight("vc6", 14, 14, "kwanda", "Duel Kwanda", 7, 26, 11, 30),
        Talk("vb7d", 1, 13, 4, 110, 25, 22, "teo") with { Type = Kind.Battle },
        Fight("vb7d", 1, 13, "teo", "Duel Teo", 23, 20, 27, 24),
        Fight("ve3", 23, 17, "neclord", "Confront Neclord", 33, 32, 47, 46),
        Fight("vf2", 9, 6, "herb", "Challenge the Crystal Core", 28, 10, 41, 22),
        Fight("vs1", 6, 8, "venus", "Challenge Venus Shell", 14, 32, 24, 44),
        Fight("vs1", 2, 16, "sonya", "Face Sonya Shulen", 22, 22, 31, 30),

        // Distinct berths, doors and return landings. No global travel picker.
        Talk("vb2", 0, 36, 21, 32, 16, 64, "toran-ferry") with { Type = Kind.Travel },
        Travel("vb2", 0, 36, "toran-ferry", 16, 61, 20, 65),
        Travel("vb2", 0, 36, "cargo", 16, 57, 20, 60),
        Travel("vb2", 0, 36, "teo", 16, 66, 20, 68),
        Travel("vb2", 0, 36, "assault", 16, 70, 20, 74),
        Travel("vb5", 0, 8, "dragon-lair", 14, 23, 20, 28),
        Travel("vb5", 0, 8, "kaku", 12, 38, 20, 45),
        Travel("vb5", 0, 8, "teo", 17, 32, 20, 36),
        Travel("vb7d", 1, 13, "kaku", 19, 28, 31, 36),
        Travel("vg1", 0, 51, "kaku", 28, 56, 37, 61),
        Travel("vb3", 0, 21, "roof", 27, 43, 33, 47),
        Travel("vc3", 0, 8, "guardian", 19, 11, 27, 17),
        Travel("vc3", 29, 3, "vault", 10, 43, 16, 48),
        Travel("vc6", 0, 27, "throne", 26, 10, 36, 17),
        Travel("vc6", 13, 3, "kwanda", 27, 13, 35, 18),
        Travel("vc6", 14, 14, "stairs", 16, 11, 22, 15),
        Travel("vd3", 0, 23, "hermitage", 51, 67, 58, 71),
        Travel("vd4", 0, 9, "rikon", 3, 44, 9, 54),
        Travel("ve6", 0, 32, "castle", 35, 9, 44, 17),
        Travel("ve3", 1, 7, "gallery", 27, 11, 35, 18),
        Travel("ve3", 5, 10, "passage", 21, 16, 27, 20),
        Travel("ve3", 5, 10, "organ", 48, 16, 55, 21),
        Travel("ve3", 23, 17, "castle-exit", 34, 58, 44, 65),
        Travel("vf1", 0, 14, "cave", 35, 22, 43, 27),
        Talk("vf3", 0, 16, 6, 29, 25, 42, "shuttle") with { Type = Kind.Travel },
        Travel("vf3", 0, 16, "shuttle", 22, 39, 30, 47),
        Travel("vf2", 0, 9, "crystal", 16, 7, 23, 13),
        Travel("vf2", 0, 9, "fortress", 33, 9, 41, 15),
        Travel("vf2", 9, 6, "fortress", 42, 9, 44, 16),
        Travel("vh1", 0, 20, "west", 24, 14, 29, 20),
        Travel("vh1", 0, 20, "balcony", 32, 14, 39, 20),
        Travel("vh1", 2, 3, "moravia", 39, 12, 44, 19),
        Travel("vh1", 6, 8, "tower", 42, 43, 50, 49),
        Travel("vh1", 6, 8, "moravia", 37, 42, 41, 48),
        Travel("vh1", 13, 6, "moravia", 6, 21, 13, 26),
        Travel("vs2", 0, 26, "lower", 16, 15, 22, 26),
        Travel("vs2", 0, 26, "return-passage", 9, 12, 15, 17),
        Travel("vs2", 0, 26, "kaku", 8, 20, 15, 28),
        Travel("vs1", 6, 8, "mechanism", 14, 45, 23, 52),
        Travel("vs1", 6, 8, "return-passage", 25, 5, 30, 12),
        Travel("vs1", 6, 8, "pier", 32, 4, 37, 12),
        Travel("vs1", 7, 4, "return-passage", 23, 9, 31, 14),
        Travel("vs1", 7, 4, "pier", 32, 9, 37, 14),
        Travel("vs1", 2, 16, "pier", 26, 15, 32, 21)
    };
}

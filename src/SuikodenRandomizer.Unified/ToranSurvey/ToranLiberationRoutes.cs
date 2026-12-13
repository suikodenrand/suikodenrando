using StarsOfDestiny.Liberation;
using System.Collections.Generic;

namespace SuikodenRandomizer.AvatarPlugin;

// The same destination policy applies to MAPINFO entrances, scripted transfers and the
// local transport. The two lake charts resolve the same towns under different village IDs.
internal static class ToranLiberationRoutes
{
    internal sealed record Route(string Id, string Label, byte Area, byte Village, byte Map, byte X, byte Y);

    internal static string? Locked(Session session, string gate)
    {
        if (gate == "cargo" && session.Data.RulesVersion == LiberationGenerator.LegacyVersion) gate = "rapids";
        var decision = session.CheckGate(gate);
        return decision.Allowed ? null : decision.Message;
    }

    internal static string? Denied(Session session, int area, int village, int map)
    {
        if (area is >= 1 and <= 7 or 9 or 10 && Locked(session, "kwaba") is { } kwaba)
            return kwaba;
        switch (area, village, map)
        {
            case (0, 5, 2) or (11, 4, 2): return Locked(session, "kwaba");
            case (1 or 9, 4 or 48 or (>= 16 and <= 30) or (>= 32 and <= 34) or 38 or (>= 44 and <= 47), _):
                return Locked(session, "ferry");
            case (1 or 9, 41, _) when !session.Has("fleet"): return "Arrange transport with Kun To in Kirov first.";
            case (1, 2, 11 or 12) when !session.Has("seika"): return "Rally Mathiu in Seika before climbing the roof.";
            case (1, 5, >= 2 and <= 6): return Locked(session, "forest");
            case (2, 5, 14 or 15 or 16) when !session.Has("dragon"): return "Defeat the dragon in the throne room first.";
            case (2, 5, _): return Locked(session, "mirror");
            case (2, not 8, _): return Locked(session, "forest");
            case (3, 3, _): return Locked(session, "prison");
            case (3, 4, _): return Locked(session, "pollen");
            case (3, 8, > 0) or (5, 0 or 2, _) when !session.Has("vincent"):
                return "Find Vincent's hidden passage at the Dragons' Den.";
            case (5, 1, _): return Locked(session, "shuttle");
            case (6, _, _) or (9, 2, _): return Locked(session, "cargo");
            case (10, 0 or 1, _): return Locked(session, "rapids");
            case (7, 0, 13): return Locked(session, "tower");
            case (7, 0, _) when !session.Has("checkpoint"): return "Turn the Northern Checkpoint before entering Moravia.";
            case (4, 1 or 2 or 5, _) when !session.Has("village"):
                return Locked(session, "lorimar") ?? "Answer the invitation in Warriors' Village first.";
            case (4, 2, 23): return Locked(session, "organ");
            case (4, 2, 9) when !session.Has("paintings"): return "Solve the gallery paintings to open that passage.";
            case (4, not 3, _): return Locked(session, "lorimar");
            case (9, 0 or 49, _): return Locked(session, "assault");
            case (5, 3, _) or (11, 8, 9): return Locked(session, "garden");
            case (11, 0, >= 17): return Locked(session, "palace");
            default: return null;
        }
    }

    internal static string? FieldDenied(Session session, int area) => area switch
    {
        1 => Locked(session, "kwaba"),
        2 => Locked(session, "forest"),
        4 => Locked(session, "lorimar"),
        5 when !session.Has("vincent") => "Find Vincent's hidden passage at the Dragons' Den.",
        6 => Locked(session, "cargo"),
        10 => Locked(session, "rapids"),
        7 when !session.Has("checkpoint") => "Turn the Northern Checkpoint before heading north.",
        9 => Locked(session, "ferry"),
        _ => null
    };

    // Spawn points come from the original inbound 03 records or MAPINFO. Provide a way
    // back even when the story scene that normally supplies the return trip was skipped.
    internal static IEnumerable<Route> From(string asset, int map, Session session)
    {
        var kaku = new Route("kaku", "Return to Kaku pier", 1, 1, 0, 19, 61);
        switch (asset, map)
        {
            case ("va3", 2): yield return new("hideout", "Move the clock", 0, 2, 1, 37, 9); break;
            case ("va3", 1): yield return new("inn", "Return to the inn", 0, 2, 2, 56, 11); break;
            case ("vb2", 0):
                yield return new("toran-ferry", "Ferry to Toran Lake Castle", 1, 4, 0, 16, 43);
                yield return new("cargo", "Cargo boat to Kirov", 6, 0, 0, 32, 58);
                yield return new("assault", "Sail to Shasarazade", 9, 0, 0, 13, 21);
                break;
            case ("vb5", 0):
                if (!session.Has("toran")) yield return new("dragon-lair", "Approach the Zombie Dragon's chamber", 1, 4, 19, 52, 43);
                yield return kaku;
                break;
            case ("vb7d", 1) or ("vg1", 0): yield return kaku; break;
            case ("vb3", 0): yield return new("roof", "Climb to Lepant's roof ladder", 1, 2, 11, 35, 16); break;
            case ("vc3", 0): yield return new("guardian", "Approach the vault guardian", 2, 2, 29, 13, 44); break;
            case ("vc3", 29): yield return new("vault", "Return to the vault entrance", 2, 2, 0, 23, 27); break;
            case ("vc6", 0): yield return new("throne", "Enter the throne room", 2, 5, 13, 31, 53); break;
            case ("vc6", 13): yield return new("kwanda", "Climb to Kwanda's rooftop", 2, 5, 14, 19, 11); break;
            case ("vc6", 14): yield return new("stairs", "Descend the rooftop stairs", 2, 5, 16, 23, 23); break;
            case ("vd3", 0): yield return new("hermitage", "Sail to Liukan's Hermitage", 10, 0, 0, 3, 48); break;
            case ("vd4", 0): yield return new("rikon", "Return to Rikon docks", 3, 2, 0, 51, 69); break;
            case ("ve6", 0): yield return new("castle", "Enter Neclord's Castle", 4, 2, 1, 31, 58); break;
            case ("ve3", 1): yield return new("gallery", "Enter the painting gallery", 4, 2, 5, 23, 38); break;
            case ("ve3", 5):
                yield return new("passage", "Take the hidden passage", 4, 2, 9, 19, 26);
                yield return new("organ", "Approach the organ hall", 4, 2, 23, 39, 60);
                break;
            case ("ve3", 23): yield return new("castle-exit", "Return to the castle foyer", 4, 2, 1, 31, 58); break;
            case ("vf1", 0): yield return new("cave", "Enter Vincent's hidden passage", 3, 8, 1, 18, 44); break;
            case ("vf3", 0): yield return new("shuttle", "Fly with Thrash to Seek Valley", 5, 1, 0, 41, 13); break;
            case ("vf2", 0) or ("vf2", 9):
                if (map == 0) yield return new("crystal", "Approach the Crystal Core", 5, 1, 9, 44, 13);
                yield return new("fortress", "Fly back to the Dragon Knights", 5, 2, 0, 49, 57);
                break;
            case ("vh1", 0):
                yield return new("west", "Enter Moravia's west room", 7, 0, 2, 44, 15);
                yield return new("balcony", "Climb to the prison balcony", 7, 0, 6, 49, 49);
                break;
            case ("vh1", 2 or 6 or 13):
                if (map == 6) yield return new("tower", "Cross to the prison tower", 7, 0, 13, 9, 25);
                yield return new("moravia", "Return to Moravia's entrance", 7, 0, 0, 31, 44);
                break;
            case ("vs2", 0):
                yield return new("lower", "Enter the lower level", 9, 49, 6, 37, 6);
                if (session.Has("floodgate")) yield return new("return-passage", "Take the return passage", 9, 49, 2, 28, 19);
                yield return kaku;
                break;
            case ("vs1", _):
                if (map == 6 && session.Has("venus")) yield return new("mechanism", "Reach the floodgate", 9, 49, 7, 37, 12);
                if (map != 2 && session.Has("floodgate")) yield return new("return-passage", "Take the return passage", 9, 49, 2, 28, 19);
                yield return new("pier", "Return to Shasarazade pier", 9, 0, 0, 13, 21);
                break;
        }
        if (asset is "vb2" or "vb5" && map == 0 && session.Has("fleet") && !session.Has("teo"))
            yield return new("teo", "Sail to Teo's battlefront", 1, 41, 1, 25, 26);
    }
}

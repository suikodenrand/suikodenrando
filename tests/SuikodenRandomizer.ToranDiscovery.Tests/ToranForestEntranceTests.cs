using System;
using SuikodenRandomizer.AvatarPlugin;

internal static class ToranForestEntranceTests
{
    internal static void Run()
    {
        var previous = (OldSrcBase.game_work.party_data, ToranCampaign.Current);
        var run = ToranCampaign.Current = new ToranCampaign { OpenWorld = true };
        try
        {
            // fieldMain computes a two-by-two entrance from (villageZX - 5, villageZY - 1).
            for (ushort x = 36; x <= 37; x++)
                for (ushort y = 16; y <= 17; y++)
                {
                    var field = new Fmain_c { map_offsetX = x, map_offsetY = y };
                    var party = OldSrcBase.game_work.party_data = new PARTY_DATA { area_no = 2, vil_no = 8, x = 24, y = 38 };
                    run.OpenWorld = false;
                    ToranDiscoveryForestEntrance.Postfix(field);
                    if ((party.area_no, party.vil_no, party.x, party.y, field.map_offsetX, field.map_offsetY) != (2, 8, 24, 38, x, y))
                        throw new InvalidOperationException("Changed a story campaign's entrance.");
                    run.OpenWorld = true;
                    ToranDiscoveryForestEntrance.Postfix(field);
                    if ((party.area_no, party.vil_no, party.map_no, party.x, party.y) != (1, 5, 0, 33, 43) ||
                        (field.map_offsetX, field.map_offsetY) != (x + 45, y + 66))
                        throw new InvalidOperationException("Great Forest did not use vb6/0 with the matching field return tile.");
                }

            foreach (var (village, map, x, y, fx, fy) in new[]
            {
                (1, 0, 40, 92, 123, 37), // Village of the Dwarves
                (6, 6, 44, 27, 54, 35),  // Great Forest east gate
                (8, 0, 24, 38, 35, 16),  // Outside the west gate
                (8, 0, 25, 38, 36, 16)   // Different entry data
            })
            {
                var field = new Fmain_c { map_offsetX = (ushort)fx, map_offsetY = (ushort)fy };
                var party = OldSrcBase.game_work.party_data = new PARTY_DATA
                {
                    area_no = 2,
                    vil_no = (byte)village,
                    map_no = (byte)map,
                    x = x,
                    y = y
                };
                ToranDiscoveryForestEntrance.Postfix(field);
                if ((party.area_no, party.vil_no, party.map_no, party.x, party.y, field.map_offsetX, field.map_offsetY) !=
                    (2, village, map, x, y, fx, fy))
                    throw new InvalidOperationException("Great Forest changed a different entrance.");
            }
            Console.WriteLine("Great Forest west gate uses the real village on all four overlap tiles. The east gate and Dwarves retain their entries.");
        }
        finally { (OldSrcBase.game_work.party_data, ToranCampaign.Current) = previous; }
    }
}

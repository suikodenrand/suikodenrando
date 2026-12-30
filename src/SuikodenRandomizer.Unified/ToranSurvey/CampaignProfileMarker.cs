using System.IO;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin;

internal static class CampaignProfileMarker
{
    internal static string? Read(string loader)
    {
        using var file = CampaignBindingFiles.OpenReadIfPresent(Path.Combine(loader, "StarsOfDestiny.profile"));
        if (file == null) return null;

        // Match the launcher's exact IDs, including archived campaigns. Changing
        // case or trimming text could make a damaged profile look like another mode.
        using var reader = new StreamReader(file);
        var buffer = new char[32]; // Longer than any valid ID. Bound reads of damaged files.
        string id = new(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length));
        return id switch
        {
            "s1/Shuffle" or "s2/Shuffle" or "s1/PermanentDeath" or "s2/PermanentDeath" or
            "s1/Nuzlocke" or "s2/Nuzlocke" or "s1/PluginsOnly" or "s2/PluginsOnly" or
            "s1/FixedRoster" or "s2/FixedRoster" or "s1/RandomRoster" or "s2/RandomRoster" or
            "s1/OpenWorld" or "s1/Liberation" => id,
            _ => throw new InvalidDataException("StarsOfDestiny.profile is invalid. Open the launcher and select the original campaign profile.")
        };
    }
}

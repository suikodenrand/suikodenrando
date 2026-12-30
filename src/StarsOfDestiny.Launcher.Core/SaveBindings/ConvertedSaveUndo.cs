using System;
using System.IO;
using System.Linq;
using System.Text;
using SuikodenRandomizer.Core.Discovery;

namespace SaveBindingEditor.Core;

internal static class ConvertedSaveUndo
{
    // The campaign belongs to a save identity, not a slot or Steam account.
    // Check written slots even if Fix has since reduced the configured range.
    internal static void RequireUnshared(ConvertedSavePlan plan)
    {
        var installation = SaveConversionScope.Installation(plan.ConfigRoot)!;
        string saves = Path.Combine(installation.FullName, "Save");
        string game = plan.Binding.Save.Game == BindingGame.SuikodenI ? "gsd1" : "gsd2";
        var destination = plan.OverridePaths().Append(plan.OutputPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        BindingJson.PlainPath(saves, false);
        if (CampaignBindingFiles.DirectoryExists(saves))
        {
            foreach (var account in new DirectoryInfo(saves).EnumerateDirectories())
            {
                if (!account.Name.All(char.IsAsciiDigit)) continue;
                Scan(Path.Combine(account.FullName, game), decodedOnly: false);
            }
        }
        Scan(Path.Combine(installation.FullName, "SuikodenFix", "Decrypted", game), decodedOnly: true);

        void Scan(string folder, bool decodedOnly)
        {
            BindingJson.PlainPath(folder, false);
            if (!CampaignBindingFiles.DirectoryExists(folder)) return;
            foreach (string path in Directory.EnumerateFiles(folder, "Data*"))
            {
                string name = Path.GetFileName(path);
                if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) name = name[..^5];
                else if (decodedOnly) continue;
                if (!name.StartsWith("Data", StringComparison.OrdinalIgnoreCase) || name.Length <= 4 ||
                    (name.Length > 5 && name[4] == '0') || !name[4..].All(char.IsAsciiDigit) || destination.Contains(path)) continue;

                NativeSaveDocument other;
                try { other = NativeSaveDocument.Load(path); }
                catch (Exception error) when (error is InvalidDataException or DecoderFallbackException)
                {
                    // An empty or malformed slot has no usable identity. Let I/O errors
                    // propagate so a locked or inaccessible save cannot be overlooked.
                    continue;
                }
                if (other.Game == plan.Binding.Save.Game && other.SaveIdentity == plan.Binding.Save.SaveIdentity)
                    throw new IOException($"Cannot undo this rebuild. {Path.GetRelativePath(installation.FullName, path)} shares its campaign settings. "
                        + "Keep the rebuild, or back up that copy and move it outside the profile before trying again.");
            }
        }
    }
}

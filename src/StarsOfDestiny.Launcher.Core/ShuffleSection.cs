using System.Collections.Generic;

namespace StarsOfDestiny.Launcher.Core;

internal sealed record ShuffleSection(string Id, string Title, string Description, params string[] Headers)
{
    internal List<(bool Changed, string[] Cells)> Rows { get; } = new();
    internal void Row(bool changed, params string[] cells) => Rows.Add((changed, cells));
}

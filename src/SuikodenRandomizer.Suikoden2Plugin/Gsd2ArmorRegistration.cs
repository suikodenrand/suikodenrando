extern alias GSD2;

using System;
using System.Collections.Generic;

namespace SuikodenRandomizer.Suikoden2Plugin;

// A direct bag write bypasses G2_min_item_move. Both Optimize and the item
// preview pass a null definition to G2_item_mvck, which then uses the result
// of G2_item_search as an index, even when it returns -1. Follow the game's
// registration path without granting another item or moving any equipment.
internal sealed class Gsd2ArmorRegistration
{
    private const int Armor = 1, Capacity = 176;
    private readonly record struct Entry(int Index, GSD2.HAVE_DATA Row, byte PreviousKind,
        GSD2.UNI_DATA? PreviousData, byte Id, GSD2.BOGU_DATA Definition);
    private readonly List<Entry> _entries = new();
    private int _started;

    // G2_have_data_put fills the first row with no == 0. Reserve one per
    // missing (kind, id), regardless of how many copies move to the bag.
    internal static Gsd2ArmorRegistration? Plan(GSD2.GAME_WORK game, byte[] transfers)
    {
        var plan = new Gsd2ArmorRegistration();
        if (transfers.Length == 0) return plan;
        if (game.have_data is not { Count: Capacity } table ||
            game.ovit_data?.bogu_data is not { } catalog) return null;
        var missing = new HashSet<byte>(transfers);
        foreach (byte id in missing)
            if (id == 0 || id >= catalog.Count || catalog[id] == null) return null;
        var free = new Queue<int>();
        for (int i = 0; i < Capacity; i++)
        {
            if (table[i] is not { } row) return null;
            if (row.no == 0)
            {
                if (free.Count < transfers.Length) free.Enqueue(i);
            }
            else if (row.kind == Armor && missing.Remove(row.no) && row.union_data == null) return null;
        }
        if (missing.Count > free.Count) return null;
        foreach (byte id in transfers)
        {
            if (!missing.Remove(id)) continue;
            int index = free.Dequeue();
            var row = table[index];
            plan._entries.Add(new Entry(index, row, row.kind, row.union_data, id, catalog[id]));
        }
        return plan;
    }

    internal void Register(GSD2.GAME_WORK game)
    {
        foreach (var entry in _entries)
        {
            if (GSD2.OldSrcBase.game_work?.Pointer != game.Pointer ||
                game.have_data is not { Count: Capacity } table ||
                table[entry.Index]?.Pointer != entry.Row.Pointer || entry.Row.no != 0 ||
                entry.Row.kind != entry.PreviousKind || entry.Row.union_data?.Pointer != entry.PreviousData?.Pointer ||
                game.ovit_data?.bogu_data?[entry.Id]?.Pointer != entry.Definition.Pointer ||
                GSD2.G2_SYS.G2_item_search(Armor, entry.Id, 0) != -1)
                throw new InvalidOperationException("Suikoden II armor lookup changed during recruitment.");
            // The native call chooses its own first free row. Never let it
            // write outside the rows this transaction knows how to restore.
            for (int i = 0; i < entry.Index; i++)
                if (table[i].no == 0) throw new InvalidOperationException("Suikoden II armor lookup order changed.");
            _started++;
            GSD2.G2_SYS.G2_have_data_put(Armor, entry.Id, entry.Definition);
            if (GSD2.G2_SYS.G2_item_search(Armor, entry.Id, 0) != entry.Index ||
                entry.Row.union_data?.Pointer != entry.Definition.Pointer)
                throw new InvalidOperationException("Suikoden II could not register transferred armor.");
        }
    }

    internal void Rollback(List<Exception> errors)
    {
        while (_started != 0)
        {
            var entry = _entries[--_started];
            try
            {
                if ((entry.Row.no != 0 && entry.Row.no != entry.Id) ||
                    (entry.Row.kind != Armor && entry.Row.kind != entry.PreviousKind) ||
                    (entry.Row.union_data?.Pointer != entry.PreviousData?.Pointer &&
                        entry.Row.union_data?.Pointer != entry.Definition.Pointer))
                    throw new InvalidOperationException("A different item claimed the armor lookup row.");
                entry.Row.no = 0;
                entry.Row.kind = entry.PreviousKind;
                entry.Row.union_data = entry.PreviousData;
                if (entry.Row.no != 0 || entry.Row.kind != entry.PreviousKind ||
                    entry.Row.union_data?.Pointer != entry.PreviousData?.Pointer)
                    throw new InvalidOperationException("Suikoden II armor lookup rollback failed.");
            }
            catch (Exception error) { errors.Add(error); }
        }
    }
}

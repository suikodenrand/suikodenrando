extern alias GSD1;

using System;

namespace SuikodenRandomizer.Unified;

// Native del_item shifts pocket references and recycles the removed record.
// add_item writes into that record. Roll back both the references and values
// unless the native exchange and the campaign slot agree.
internal sealed class S1RuneMasterChange
{
    private readonly record struct Pocket(ushort Id, byte Flags, byte Data)
    {
        internal static Pocket Read(GSD1.PLAYER_ITEM item) => new(item.item_id, item.soubi, item.data);
    }

    private readonly StoryRuneSelection _slot;
    private readonly GSD1.PLAYER_BASE _hero, _holder;
    private readonly GSD1.PLAYER_MONSYO _story;
    private readonly byte _before, _after, _count;
    private readonly int _consumed;
    private readonly GSD1.PLAYER_ITEM[] _records;
    private readonly Pocket[] _values;

    private S1RuneMasterChange(StoryRuneSelection slot, GSD1.PLAYER_BASE hero, GSD1.PLAYER_BASE holder,
        OrbChoice? orb, int length)
    {
        _slot = slot;
        _hero = hero;
        _holder = holder;
        _story = hero.monsyo_data;
        _before = slot.Equipped;
        _after = (byte)(orb?.Rune ?? 0);
        _count = holder.item_kazu;
        _consumed = orb?.Slot ?? -1;
        _records = new GSD1.PLAYER_ITEM[length];
        _values = new Pocket[length];
        for (int i = 0; i < length; i++)
        {
            _records[i] = holder.item[i];
            _values[i] = Pocket.Read(_records[i]);
        }
        hero.monsyo_data = new GSD1.PLAYER_MONSYO { monsyo_id = _before };
    }

    internal static S1RuneMasterChange? Begin(StoryRuneSelection slot, GSD1.PLAYER_BASE hero,
        GSD1.PLAYER_BASE holder, OrbChoice? orb)
    {
        int length = holder.item_kazu + (orb == null ? 1 : 0);
        if (holder.item is not { } items || length > 9 || length > items.Count) return null;
        for (int i = 0; i < length; i++)
            if (items[i] == null) return null;
        if (orb is { } incoming && ((uint)incoming.Slot >= holder.item_kazu ||
            items[incoming.Slot].item_id != incoming.Item || items[incoming.Slot].soubi != 0)) return null;
        return new S1RuneMasterChange(slot, hero, holder, orb, length);
    }

    private bool CorrectPockets()
    {
        var items = _holder.item;
        int next = 0;
        for (int i = 0; i < _count; i++)
        {
            if (i == _consumed) continue;
            if (Pocket.Read(items[next++]) != _values[i]) return false;
        }
        if (_before != 0)
        {
            int returned = GSD1.h_monsyo_c.GetMonsyoItemId(_before);
            if (returned <= 0 || Pocket.Read(items[next++]) != new Pocket((ushort)returned, 0, 0)) return false;
        }
        return next == _holder.item_kazu;
    }

    internal void Finish(bool completed)
    {
        bool accepted = false;
        try
        {
            var ordinary = _hero.monsyo_data;
            _hero.monsyo_data = _story;
            accepted = completed && ordinary.monsyo_id == _after && CorrectPockets() &&
                ReferenceEquals(_slot, StoryRuneSlots.Field(1)) && _slot.TryChange(_before, _after);
        }
        finally
        {
            if (!accepted)
            {
                _hero.monsyo_data = _story;
                for (int i = 0; i < _records.Length; i++)
                {
                    var item = _records[i];
                    _holder.item[i] = item;
                    item.item_id = _values[i].Id;
                    item.soubi = _values[i].Flags;
                    item.data = _values[i].Data;
                }
                _holder.item_kazu = _count;
                GSD1.P_sound_c.Qsd_call(0x505, false);
            }
        }
    }
}

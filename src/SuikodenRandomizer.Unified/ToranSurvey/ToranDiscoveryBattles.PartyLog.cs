extern alias GSD1;

using System;
using System.Text;
using SuikodenRandomizer.Core;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranDiscoveryBattles
{
    private sealed partial class CombatJournal
    {
        private static readonly string[] Stats = { "STR", "DEX", "PROT", "SPD", "MAG", "LCK", "ATK", "DEF" };
        private static readonly string[] Gear = { "head", "body", "shield", "accessory1", "accessory2" };
        private readonly bool[] _recorded = new bool[7];

        // Use the same one-based actor as HIT/HP, never the save's resident
        // order or rendered name. Only log static catalog names, not user text.
        private void RecordMember(Encounter state, GSD1.BATTLE_WORK work, GSD1.PM_DATA row, int i, bool final)
        {
            string prefix = "PARTY " + Slot(i);
            try
            {
                var lineup = work.p_battle_data;
                var player = lineup != null && i < lineup.Count ? lineup[i]?.player_data : null;
                var fighter = player?.player_base;
                var active = row.noryoku;
                bool matched = player != null && fighter != null && player.chara_id == fighter.chara_no &&
                    fighter.level > 0;
                // HP can be initialized before the attack/defense calculation.
                // Retry during setup only, then capture available data before the first hit.
                if (!final && (!matched || active == null || active.Count < 8 || active[6] == 0)) return;
                _recorded[i] = true;
                var line = new StringBuilder(prefix);
                if (matched && fighter != null)
                {
                    int role = fighter.chara_no;
                    int donor = state.Campaign.MapDisplayId(role);
                    line.Append($" role={role} donor={donor} fighter=\"{CombatCatalog.GetName(donor)}\" level={fighter.level} exp={fighter.exp}");
                }
                else line.Append(" identity=unavailable");
                line.Append($" position={row.kougeki_position} status=0x{row.status:X4}");
                // calc_attack_damage reads noryoku[6] and [7] after gear.
                for (int n = 0; n < Stats.Length; n++)
                    line.Append(' ').Append(Stats[n]).Append('=').Append(active != null && n < active.Count ? active[n].ToString() : "?");
                if (matched && fighter != null) AppendLoadout(line, fighter, state.Campaign);
                else line.Append(" equipment=unavailable");
                Write(line.ToString());
            }
            catch (Exception error)
            {
                // A bad optional record must not suppress the other actors or the hit log.
                _recorded[i] = true;
                Write($"{prefix} unavailable={error.GetType().Name}");
            }
        }

        private static string Rune(int id) => id switch
        {
            0 => "none",
            ViktorCheckpointData.SoulEaterRune => "\"1:Soul Eater\"",
            _ => id < SpoilerCatalog.Runes.Length ? $"\"{id}:{SpoilerCatalog.Runes[id]}\"" : id.ToString()
        };

        private static void AppendLoadout(StringBuilder line, GSD1.PLAYER_BASE fighter, AvatarRuntime run)
        {
            var raw = fighter.noryoku;
            for (int n = 0; n < 6; n++)
                line.Append(" base").Append(Stats[n]).Append('=').Append(raw != null && n < raw.Count ? raw[n].ToString() : "?");
            var mp = fighter.magic_point;
            line.Append(" MP=");
            for (int n = 1; n <= 4; n++)
            {
                if (n > 1) line.Append('/');
                line.Append(mp != null && n < mp.Count ? mp[n].ToString() : "?");
            }
            if (fighter.buki_data is { } weapon)
            {
                line.Append($" weaponId={weapon.buki_id} weaponLevel={weapon.level} weaponRunes=");
                if (weapon.monsyo is { Count: > 0 } slots)
                {
                    for (int n = 0; n < Math.Min(slots.Count, 8); n++)
                    {
                        if (n > 0) line.Append(',');
                        line.Append(slots[n]);
                    }
                }
                else line.Append('?');
            }
            else line.Append(" weaponId=? weaponLevel=?");
            if (fighter.monsyo_data is { } rune)
                line.Append($" rune={Rune(rune.monsyo_id)} runeLevel={rune.monsyo_level}");
            else line.Append(" rune=?");
            if (fighter.chara_no == CombatCatalog.TirId) line.Append(" extraRune=").Append(Rune(run.StoryRunes.Equipped));

            var items = fighter.item;
            int count = fighter.item_kazu;
            if (count > 9 || (count > 0 && (items == null || items.Count < count)))
            {
                line.Append(" equipment=unavailable");
                return;
            }
            var worn = new string?[Gear.Length];
            bool incomplete = false;
            for (int n = 0; n < count; n++)
            {
                if (items![n] is not { } item) { incomplete = true; continue; }
                int slot = item.soubi & 0x7f; // High bit locks a worn item.
                if (slot == 0) continue;
                if (slot > Gear.Length) { incomplete = true; continue; }
                int id = item.item_id;
                string name = id < SpoilerCatalog.Items.Length ? SpoilerCatalog.Items[id].Name : "unknown";
                worn[slot - 1] = worn[slot - 1] != null || id == 0 ? "?" :
                    $"\"{id}:{name}\"" + ((item.soubi & 0x80) != 0 ? "[locked]" : "");
            }
            for (int n = 0; n < Gear.Length; n++)
                line.Append(' ').Append(Gear[n]).Append('=').Append(worn[n] ?? (incomplete ? "?" : "none"));
        }
    }
}

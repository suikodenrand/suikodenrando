namespace SuikodenRandomizer.Core;

public static class EquipmentLockOptions
{
    public const string FileName = "agilen.starsofdestiny.equipment.cfg";
    public const string Section = "Equipment";
    public const string Key = "UnlockCharacterEquipmentAndRunes";
    public const string SettingId = "equipment." + Key;
    public const bool DefaultEnabled = true;
    // A separate opt-in. Existing profiles that relax starting locks must
    // keep their class, elemental, level and story restrictions on upgrade.
    public const string UnrestrictedKey = "UnlockAllEquipmentAndRuneSlots";
    public const string UnrestrictedId = "equipment." + UnrestrictedKey;
    public const bool UnrestrictedDefault = false;
}

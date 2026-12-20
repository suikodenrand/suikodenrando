using System;
using System.Collections.Generic;
using System.Linq;
using ShareUI.Component;

namespace HarmonyLib
{
    public sealed class HarmonyPatch(Type owner, string method) : Attribute
    {
        public Type Owner => owner;
        public string Method => method;
    }
    public sealed class HarmonyPrefix : Attribute { }
    public sealed class HarmonyPostfix : Attribute { }
}

namespace Il2CppInterop.Runtime
{
    public static class Il2CppType { public static Type Of<T>() => typeof(T); }
}

namespace Il2CppInterop.Runtime.InteropTypes.Arrays
{
    public sealed class Il2CppStringArray(string[] data) : List<string>(data);
}

// Only the method names are consumed by the two Harmony declarations.
public static class UICharacterStatusExtension
{
    public static void SetCharacterStatus(CharacterDetailSetter ui, int role, object? face) { }
    public static void SetCharacterStatus(CharacterDetailSetter ui, object? command, int role) { }
    public static void SetNonCombatCharacterStatus(CharacterDetailSetter ui, object? command, int role) { }
}

public sealed record MONSYO_DATA(int name);
public static class G_monsyo_c_data
{
    public static List<MONSYO_DATA> monsyo_data_table = Enumerable.Range(100, 32).Select(id => new MONSYO_DATA(id)).ToList();
}

public static class G1_string_id_h
{
    public static string G1_SID_MSG(int id) => id switch
    {
        101 => "Dévoreur d'âmes",
        102 => "Rune de feu",
        103 => "Rune de l’eau",
        _ => ""
    };
}

#pragma warning disable CS8981 // Match the lowercase name exported by GSD2.
public static class fcommand
#pragma warning restore CS8981
{
    public static string FCGetMonsyoName(int id) => id switch
    {
        1 => "Rune de feu",
        3 => "Rune de l’eau",
        9 => "?9",
        13 => "Bouclier lumineux",
        _ => ""
    };
}

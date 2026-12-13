using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core;

namespace StarsOfDestiny.Liberation;

public enum CompanyClass { Guard, Rider, Archer, Rune, Scout }
public enum Talent { None, Bulwark, Rally, Focus, Gale, Mend, Feint, SoulEater }
public enum ArmyOrder { Wait, Guard, Attack, Gale, Mend, Feint, SoulEater }
public enum BattleState { Formation, Player, Empire, Victory, Defeat }

public sealed class PannuCompany
{
    private readonly int[] _stars = { -1, -1, -1 };
    private int _used;
    internal PannuCompany(int id)
    {
        Id = id;
        Stars = Array.AsReadOnly(_stars);
        Volunteer = id switch { 1 => CompanyClass.Rider, 2 => CompanyClass.Archer, _ => CompanyClass.Guard };
    }

    public int Id { get; }
    public bool Enemy => Id >= 3;
    public IReadOnlyList<int> Stars { get; }
    public CompanyClass Volunteer { get; internal set; }
    public CompanyClass Class => Stars[0] < 0 ? Volunteer : Role(Stars[0]).Class;
    public int Position { get; internal set; }
    public int Wounds { get; internal set; }
    public bool Active => Wounds < 2;
    public bool Spent { get; internal set; }
    public bool Guarding { get; internal set; }
    public bool Replied { get; internal set; }
    public bool Inspired { get; internal set; }
    public string Name => Enemy ? EnemyName : Stars[0] >= 0 ? StarName(Stars[0]) : "Volunteer " + (Id + 1);
    internal string EnemyName { get; set; } = "";
    public static string StarName(int id) => id == 7 ? "Liukan" : CombatCatalog.GetName(id);
    public int Move => (Class switch { CompanyClass.Rider => 4, CompanyClass.Archer or CompanyClass.Rune => 2, _ => 3 }) + (Inspired ? 2 : 0);
    public int Attack => (Class switch { CompanyClass.Rider or CompanyClass.Rune => 7, CompanyClass.Scout => 5, _ => 6 }) + (Has(Talent.Rally) ? 1 : 0);
    public int Defense => (Class switch { CompanyClass.Guard => 7, CompanyClass.Scout => 6, CompanyClass.Rune => 4, _ => 5 }) + (Has(Talent.Bulwark) ? 1 : 0);
    public int MinRange => Class == CompanyClass.Archer ? 2 : 1;
    public int MaxRange => Class == CompanyClass.Archer ? 3 : Class == CompanyClass.Rune ? 2 : 1;
    public string Range => MinRange == MaxRange ? "1" : MinRange + "-" + MaxRange;
    public bool Has(Talent trait) => trait != Talent.None && _stars.Any(id => id >= 0 && Role(id).Trait == trait);
    public bool Ready(Talent trait) => Has(trait) && (_used & (1 << (int)trait)) == 0;
    internal void Use(Talent trait) => _used |= 1 << (int)trait;
    internal void Set(int slot, int star) => _stars[slot] = star;
    internal void Reset(int square)
    {
        Position = square;
        _used = Wounds = 0;
        ResetRound();
    }
    internal void ResetRound() => Spent = Guarding = Replied = Inspired = false;

    public static (CompanyClass Class, Talent Trait) Role(int id) => id switch
    {
        2 or 16 or 21 or 25 or 30 or 42 or 62 or 63 or 74 or 80 or 107 => (CompanyClass.Guard, Talent.Bulwark),
        6 or 12 or 13 or 14 or 35 or 37 or 65 or 66 or 81 or 91 => (CompanyClass.Guard, Talent.Rally),
        5 or 20 or 69 or 70 or 71 or 72 or 73 or 92 or 95 or 101 or 102 => (CompanyClass.Guard, Talent.Mend),
        8 => (CompanyClass.Guard, Talent.SoulEater),
        10 or 19 or 29 or 32 or 36 or 38 or 48 or 49 or 75 => (CompanyClass.Rider, Talent.Gale),
        11 or 17 or 40 or 41 or 43 => (CompanyClass.Rider, Talent.Rally),
        1 or 3 or 4 or 9 or 31 or 47 or 51 or 53 or 68 => (CompanyClass.Archer, Talent.Focus),
        39 or 76 => (CompanyClass.Archer, Talent.Feint),
        0 or 7 or 18 or 54 or 59 => (CompanyClass.Rune, Talent.Mend),
        26 or 28 or 33 or 56 or 61 => (CompanyClass.Rune, Talent.Gale),
        64 or 67 => (CompanyClass.Rune, Talent.Focus),
        15 or 22 or 23 or 45 or 55 => (CompanyClass.Scout, Talent.Feint),
        52 => (CompanyClass.Scout, Talent.Bulwark),
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };
}

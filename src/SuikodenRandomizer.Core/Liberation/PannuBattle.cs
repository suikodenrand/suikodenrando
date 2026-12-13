using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using SuikodenRandomizer.Core;

namespace StarsOfDestiny.Liberation;

// Cell numbers are row-major. Simulation never polls input, Unity, or the campaign RNG.
public sealed class PannuBattle
{
    public const int Width = 13, Height = 9, Size = Width * Height, Gate = 19;
    private static readonly int[] Starts = { 94, 97, 100, 32, 43, 47 };
    private static readonly string[] Board =
    {
        "#####===#####",
        "######G######",
        ".TT...=...TT.",
        ".TT.=.=.=.TT.",
        "~~~~B~~~B~~~~",
        "..T.=...=.T..",
        "T.=========.T",
        ".T..=.=.=..T.",
        "......=......"
    };

    public static char Tile(int cell) => (uint)cell < Size ? Board[cell / Width][cell % Width] : '#';
    public static string Label(int cell) => (char)('A' + cell % Width) + (cell / Width + 1).ToString();
    public static int Distance(int a, int b) => Math.Abs(a % Width - b % Width) + Math.Abs(a / Width - b / Width);
    public static bool Open(int cell) => Tile(cell) is not ('#' or '~');
    private readonly string _key;
    public IReadOnlyList<PannuCompany> Companies { get; }
    public IReadOnlyList<int> Roster { get; }
    public int AdvanceBridge { get; }
    public BattleState State { get; private set; }
    public int Round { get; private set; }
    public string Report { get; private set; } = "";
    public bool GateTaken { get; private set; }
    public int LastActor { get; private set; } = -1;
    public int LastTarget { get; private set; } = -1;
    public static int SeedBridge(string seed) => (Sample(seed, "bridge") & 1) == 0 ? 56 : 60;

    // Use separate, versioned samples for setup, attack and reply. Reopening
    // a forecast, animation speed, retries and other shuffles cannot consume a roll.
    private static uint Sample(string seed, string value)
    {
        using var hash = SHA256.Create();
        var b = hash.ComputeHash(Encoding.UTF8.GetBytes("pannu-v1/" + seed + "/" + value));
        return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
    }

    public PannuBattle(string seed, IEnumerable<int> roster)
    {
        _key = seed;
        AdvanceBridge = SeedBridge(seed);
        Roster = Array.AsReadOnly(roster.Where(id => id == CombatCatalog.TirId || CombatCatalog.IsNormalCombat(id))
            .Distinct().OrderBy(id => id == CombatCatalog.TirId ? "" : PannuCompany.StarName(id), StringComparer.Ordinal).ToArray());
        Companies = Array.AsReadOnly(Enumerable.Range(0, 6).Select(i => new PannuCompany(i)).ToArray());
        Companies[3].EnemyName = Roster.Contains(25) ? "Imperial deputy" : "Kwanda Rosman";
        Companies[4].EnemyName = "West guard";
        Companies[5].EnemyName = "East guard";
        Reset();
        Auto();
    }

    public void Reset()
    {
        Round = 0;
        State = BattleState.Formation;
        GateTaken = false;
        LastActor = LastTarget = -1;
        for (int i = 0; i < 6; i++) Companies[i].Reset(Starts[i]);
        Report = "On round 2 the " + (AdvanceBridge == 56 ? "west" : "east") + " guard will try to take " + Label(AdvanceBridge) + ".";
    }

    public void Auto()
    {
        if (State != BattleState.Formation) return;
        var pool = Roster.ToList();
        for (int i = 0; i < 9; i++) Companies[i % 3].Set(i / 3, -1);
        for (int i = 0; i < 9 && pool.Count != 0; i++)
        {
            var u = Companies[i % 3];
            int pick = i < 3 ? pool.FindIndex(id => PannuCompany.Role(id).Class == u.Volunteer)
                : pool.FindIndex(id => !u.Has(PannuCompany.Role(id).Trait));
            if (pick < 0) pick = 0;
            u.Set(i / 3, pool[pick]);
            pool.RemoveAt(pick);
        }
    }

    // A Star already assigned to a different slot changes places with the current selection.
    public bool Assign(int team, int slot, int id, CompanyClass volunteer = CompanyClass.Guard)
    {
        if (State != BattleState.Formation || (uint)team >= 3 || (uint)slot >= 3 || (uint)volunteer > 4 ||
            (id != -1 && !Roster.Contains(id))) return false;
        var u = Companies[team];
        if (id >= 0)
            for (int i = 0; i < 9; i++)
                if (Companies[i / 3].Stars[i % 3] == id)
                {
                    Companies[i / 3].Set(i % 3, u.Stars[slot]);
                    break;
                }
        u.Set(slot, id);
        if (slot == 0 && id == -1) u.Volunteer = volunteer;
        return true;
    }

    public void Deploy()
    {
        if (State != BattleState.Formation) return;
        Round = 1;
        State = BattleState.Player;
    }

    public PannuCompany? At(int square) => Companies.FirstOrDefault(u => u.Active && u.Position == square);
    public static IEnumerable<int> Neighbors(int square)
    {
        if (square >= Width) yield return square - Width;
        if (square % Width > 0) yield return square - 1;
        if (square % Width < Width - 1) yield return square + 1;
        if (square < Size - Width) yield return square + Width;
    }

    private static int Cost(PannuCompany u, int p) => Tile(p) != 'T' ? 1 : u.Class switch
    {
        CompanyClass.Rider => 3,
        CompanyClass.Scout => 1,
        _ => 2
    };

    private Dictionary<int, int> Travel(PannuCompany u, int limit)
    {
        var cost = new Dictionary<int, int> { [u.Position] = 0 };
        var queue = new Queue<int>();
        queue.Enqueue(u.Position);
        while (queue.Count > 0)
        {
            int p = queue.Dequeue();
            foreach (int n in Neighbors(p))
            {
                if (!Open(n) || At(n) is { } v && v.Enemy != u.Enemy) continue;
                int total = cost[p] + Cost(u, n);
                if (total > limit || cost.TryGetValue(n, out int old) && total >= old) continue;
                cost[n] = total;
                queue.Enqueue(n);
            }
        }
        return cost;
    }

    public int[] Moves(PannuCompany u) => !u.Active || u.Spent ? Array.Empty<int>() :
        Travel(u, u.Move).Keys.Where(p => p == u.Position || At(p) == null).OrderBy(p => p).ToArray();

    // Only walls obscure the view. Water and friendly or hostile companies do not.
    private static bool Visible(int p, int q)
    {
        if (p == q) return true;
        int dist = Distance(p, q);
        return Neighbors(p).Any(n => Distance(n, q) < dist && Tile(n) != '#' && Visible(n, q));
    }
    public static bool InRange(PannuCompany unit, int from, int target)
    {
        int d = Distance(from, target);
        return d >= unit.MinRange && d <= unit.MaxRange && Visible(from, target);
    }

    public int Chance(PannuCompany a, int from, PannuCompany d, int target, bool reply = false)
    {
        if (!InRange(a, from, target) || (reply && a.Replied)) return 0;
        int chance = 75 + 10 * (a.Attack - d.Defense);
        if (Companies.Any(x => x != a && x.Active && x.Enemy == a.Enemy && Distance(x.Position, target) == 1)) chance += 10;
        if (!reply && from == a.Position && a.Has(Talent.Focus)) chance += 10;
        if (Tile(target) == 'T') chance -= 15;
        if (d.Guarding) chance -= 20;
        return Math.Max(35, Math.Min(95, chance - (reply ? 15 : 0)));
    }

    public static Talent Skill(ArmyOrder order) => order switch
    {
        ArmyOrder.Feint => Talent.Feint,
        ArmyOrder.Gale => Talent.Gale,
        ArmyOrder.Mend => Talent.Mend,
        ArmyOrder.SoulEater => Talent.SoulEater,
        _ => Talent.None
    };

    public static bool CanTarget(PannuCompany u, int from, ArmyOrder order, PannuCompany v)
    {
        if (!u.Active || !v.Active || (uint)from >= Size) return false;
        if (order == ArmyOrder.Attack) return u.Enemy != v.Enemy && InRange(u, from, v.Position);
        if (!u.Ready(Skill(order))) return false;
        int pos = v == u ? from : v.Position;
        if (Distance(from, pos) > (order == ArmyOrder.Feint ? 3 : 2) || !Visible(from, pos)) return false;
        return order switch
        {
            ArmyOrder.Gale => !v.Enemy && v != u && !v.Spent && !v.Inspired,
            ArmyOrder.Mend => !v.Enemy && v.Wounds == 1,
            ArmyOrder.Feint => v.Enemy && !v.Replied,
            ArmyOrder.SoulEater => v.Enemy,
            _ => false
        };
    }

    private bool Strike(PannuCompany a, PannuCompany d, int percent, bool reply)
    {
        uint roll = Sample(_key, FormattableString.Invariant($"{Round}/{a.Id}/{d.Id}/{(reply ? 1 : 0)}"));
        bool hit = roll % 100 < percent;
        if (hit) d.Wounds++;
        return hit;
    }

    public bool Act(int id, int destination, ArmyOrder order, int target = -1)
    {
        if (State != BattleState.Player || (uint)id >= 3 || (uint)target < 6 && target == id && order != ArmyOrder.Mend) return false;
        var u = Companies[id];
        if (!Moves(u).Contains(destination)) return false;
        var v = (uint)target < 6 ? Companies[target] : null;
        if (order is ArmyOrder.Wait or ArmyOrder.Guard ? target != -1 : v is null || !CanTarget(u, destination, order, v)) return false;
        Execute(u, destination, order, v);
        if (State == BattleState.Player && Companies.All(x => x.Enemy || x.Spent || !x.Active)) EndPhase();
        return true;
    }

    private void Execute(PannuCompany a, int destination, ArmyOrder order, PannuCompany? d)
    {
        int attack = d is not null && order == ArmyOrder.Attack ? Chance(a, destination, d, d.Position) : 0;
        a.Position = destination;
        a.Spent = true;
        LastActor = a.Id;
        LastTarget = d?.Id ?? -1;
        string text = a.Name + " at " + Label(destination);
        if (d is null)
        {
            a.Guarding = order == ArmyOrder.Guard;
            text += a.Guarding ? " guards." : " waits.";
        }
        else if (order == ArmyOrder.Attack)
        {
            text = a.Name + (Strike(a, d, attack, false) ? " hits " : " misses ") + d.Name + ".";
            int chance = Chance(d, d.Position, a, a.Position, true);
            if (d.Active && chance > 0)
            {
                d.Replied = true;
                text += Strike(d, a, chance, true) ? " Reply hits." : " Reply misses.";
            }
        }
        else
        {
            a.Use(Skill(order));
            text = a.Name + " uses " + (order == ArmyOrder.SoulEater ? "Soul Eater" : order.ToString()) + " on " + d.Name + ".";
            switch (order)
            {
                case ArmyOrder.SoulEater: d.Wounds++; break;
                case ArmyOrder.Feint: d.Replied = true; break;
                case ArmyOrder.Mend: d.Wounds--; break;
                case ArmyOrder.Gale: d.Inspired = true; break;
            }
        }

        if (!a.Active || d is { Active: false }) text += " " + (!a.Active ? a.Name : d!.Name) + " withdraws.";
        Report = text;
        GateTaken = !a.Enemy && a.Active && destination == Gate;
        if (GateTaken || !Companies.Any(x => x.Active && x.Enemy)) State = BattleState.Victory;
        else if (!Companies.Any(x => x.Active && !x.Enemy)) State = BattleState.Defeat;
    }

    public void EndPhase()
    {
        if (State != BattleState.Player) return;
        foreach (var u in Companies) if (!u.Enemy) u.Spent = true;
        State = BattleState.Empire;
    }

    // One activation per call so the host can show each move and its outcome.
    public void AdvanceEmpire()
    {
        if (State != BattleState.Empire) return;
        int advance = AdvanceBridge == 56 ? 4 : 5;
        var u = Companies.Where(c => c.Enemy && c.Active && !c.Spent).OrderBy(c => c.Id == advance ? -1 : c.Id).FirstOrDefault();
        if (u is null)
        {
            Round++;
            foreach (var c in Companies) c.ResetRound();
            State = BattleState.Player;
            return;
        }

        var moves = Moves(u);
        var targets = Companies.Where(c => !c.Enemy && c.Active).ToArray();
        int dest = u.Position;
        bool push = u.Id == advance && Round == 2 && moves.Contains(AdvanceBridge);
        if (push) dest = AdvanceBridge;
        else if (Round >= 3)
        {
            // Hold the gate until the player breaks through. The two bridge
            // companies pursue nearby opponents, using paths around the river.
            var legal = u.Id == 3 && Round < 6 ? moves.Where(p => Distance(p, Gate) <= 2).ToArray() : moves;
            var nearest = targets.Select(x => (Unit: x, Costs: Travel(x, Size * 3))).ToArray();
            dest = legal.OrderBy(p => targets.Any(x => InRange(u, p, x.Position)) ? 0 : 1)
                .ThenBy(p => nearest.Min(x => Neighbors(p).Min(n => x.Costs.TryGetValue(n, out int d) ? d : Size * 4)))
                .ThenBy(p => Distance(p, u.Position)).ThenBy(p => p).First();
        }
        var victim = targets.Where(x => InRange(u, dest, x.Position)).OrderByDescending(x => x.Wounds)
            .ThenByDescending(x => Chance(u, dest, x, x.Position)).ThenBy(x => x.Id).FirstOrDefault();
        // Guard expires at the round boundary, before the player can attack again.
        Execute(u, dest, victim == null ? ArmyOrder.Wait : ArmyOrder.Attack, victim);
    }
}

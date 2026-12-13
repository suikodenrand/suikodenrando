using System;
using System.Collections.Generic;
using System.Linq;
using StarsOfDestiny.Liberation;

namespace SuikodenRandomizer.AvatarPlugin;

internal enum PannuPage { Briefing, Arrange, Assign, Select, Move, Order, Target, Menu, EndPhase, Retreat, Enemy, Result, Closed }
internal enum PannuKey { None, Up, Down, Left, Right, Ok, Back, Next, Previous, Menu }

// Shared by the in-game board and the practice executable. Movement stays
// provisional until a complete order is accepted by the simulation.
internal sealed class PannuController
{
    internal PannuBattle Battle { get; }
    internal PannuPage Page { get; private set; }
    internal int Cursor { get; private set; }
    internal int Choice { get; private set; }
    internal int Slot { get; private set; }
    internal int Destination { get; private set; }
    internal PannuCompany? Actor { get; private set; }
    internal int[] Moves { get; private set; } = Array.Empty<int>();
    internal ArmyOrder[] Orders { get; private set; } = Array.Empty<ArmyOrder>();
    internal PannuCompany[] Targets { get; private set; } = Array.Empty<PannuCompany>();
    internal ArmyOrder Order => Orders[_orderIndex];
    internal bool Fast { get; private set; }
    internal bool Accepted { get; private set; }
    internal bool Closed => Page == PannuPage.Closed;
    internal int FirstVisible => Math.Max(0, Math.Min(Choice - 3, Options.Length - 7));
    internal string[] Options { get; private set; } = Array.Empty<string>();
    internal double Remaining { get; private set; }
    private double _exchange;
    private double Duration => Fast ? .26 : 1.32;
    internal bool Exchanging => _exchange > 0;
    internal double Progress => 1 - _exchange / Duration;
    private void ShowExchange()
    {
        if (Battle.LastTarget >= 0 && Battle.Companies[Battle.LastActor].Enemy != Battle.Companies[Battle.LastTarget].Enemy)
            _exchange = Duration;
    }
    private int _orderIndex;
    private int _pickOffset;
    private int _last;

    internal PannuController(PannuBattle battle)
    {
        Battle = battle;
        Brief();
    }

    private void List(PannuPage page, int selected, params string[] options)
    {
        Page = page;
        Choice = selected;
        Options = options;
    }

    internal void Restart()
    {
        Accepted = false;
        Brief();
    }

    private void Brief()
    {
        Actor = null;
        Slot = 0;
        List(PannuPage.Briefing, 0, "Deploy", "Edit formation", "Auto arrange", "Leave");
    }

    private void Select(int direction)
    {
        Page = PannuPage.Select;
        Options = Array.Empty<string>();
        Actor = null;
        for (int i = 0; i < 3; i++)
        {
            _last = (_last + 3 + direction) % 3;
            var u = Battle.Companies[_last];
            if (u.Active && !u.Spent) { Cursor = u.Position; return; }
        }
    }

    private void Pick()
    {
        var u = Battle.Companies[Slot / 3];
        int current = u.Stars[Slot % 3];
        var items = new List<string>();
        if (Slot % 3 == 0)
            for (int i = 0; i < 5; i++) items.Add("Volunteer   /   " + (CompanyClass)i);
        else items.Add("Empty slot");
        _pickOffset = items.Count;
        int selection = current < 0 && Slot % 3 == 0 ? (int)u.Volunteer : 0;
        foreach (int id in Battle.Roster)
        {
            if (id == current) selection = items.Count;
            var assigned = Battle.Companies.FirstOrDefault(c => c.Stars.Contains(id));
            items.Add(PannuCompany.StarName(id) + (assigned == null ? "" : "   [" + (assigned.Id + 1) + "]"));
        }
        List(PannuPage.Assign, selection, items.ToArray());
    }

    internal int PickedStar => Choice < _pickOffset ? -1 : Battle.Roster[Choice - _pickOffset];

    private void ChooseDestination()
    {
        if (!Moves.Contains(Cursor)) return;
        Destination = Cursor;
        Orders = new[] { ArmyOrder.Attack, ArmyOrder.SoulEater, ArmyOrder.Feint, ArmyOrder.Mend, ArmyOrder.Gale, ArmyOrder.Guard, ArmyOrder.Wait }
            .Where(o => o is ArmyOrder.Guard or ArmyOrder.Wait || Battle.Companies.Any(v => PannuBattle.CanTarget(Actor!, Destination, o, v))).ToArray();
        _orderIndex = 0;
        ShowOrders();
    }

    private void ShowOrders()
    {
        Cursor = Destination;
        List(PannuPage.Order, _orderIndex, Orders.Select(o => o == ArmyOrder.SoulEater ? "Soul Eater" : o.ToString()).ToArray());
    }

    private void Commit(int target)
    {
        if (!Battle.Act(Actor!.Id, Destination, Order, target)) { ShowOrders(); return; }
        Actor = null;
        Resolve();
        ShowExchange();
    }

    private void Resolve()
    {
        switch (Battle.State)
        {
            case BattleState.Empire:
                Page = PannuPage.Enemy;
                Options = Array.Empty<string>();
                Remaining = Fast ? .22 : 1.4;
                break;
            case BattleState.Player: Select(1); break;
            case BattleState.Victory: List(PannuPage.Result, 0, "Continue"); break;
            case BattleState.Defeat: List(PannuPage.Result, 0, "Try again", "Leave"); break;
        }
    }

    internal void Tick(double seconds)
    {
        if (Exchanging) { _exchange = Math.Max(0, _exchange - seconds); return; }
        if (Page != PannuPage.Enemy) return;
        Remaining -= seconds;
        if (Remaining > 0) return;
        Battle.AdvanceEmpire();
        if (Battle.State != BattleState.Player) ShowExchange();
        if (Battle.LastActor >= 0) Cursor = Battle.Companies[Battle.LastActor].Position;
        if (Battle.State == BattleState.Player) _last = 2;
        Resolve();
    }

    private void Menu(int index = 0) => List(PannuPage.Menu, index, "Resume", "End phase", Fast ? "Speed   /   Fast" : "Speed   /   Normal", "Withdraw");

    internal void Input(PannuKey key)
    {
        if (Closed || key == PannuKey.None) return;
        if (Exchanging) { _exchange = 0; return; }
        bool ok = key == PannuKey.Ok, back = key == PannuKey.Back;
        int x = key == PannuKey.Right ? 1 : key == PannuKey.Left ? -1 : 0;
        int y = key == PannuKey.Down ? 1 : key == PannuKey.Up ? -1 : 0;
        int cycle = key == PannuKey.Next ? 1 : key == PannuKey.Previous ? -1 : 0;
        if (Page == PannuPage.Enemy)
        {
            if (ok) Remaining = 0;
            if (key == PannuKey.Menu) Fast = !Fast;
            return;
        }
        if (Page == PannuPage.Arrange)
        {
            if (back) { Brief(); return; }
            if (ok) { Pick(); return; }
            Slot = ((Slot / 3 + 3 + x + cycle) % 3) * 3 + (Slot % 3 + 3 + y) % 3;
            return;
        }
        if (Page is PannuPage.Move or PannuPage.Select)
        {
            if (Page == PannuPage.Move && back) { Cursor = Actor!.Position; Actor = null; Page = PannuPage.Select; return; }
            if (back || key == PannuKey.Menu) { Actor = null; Menu(); return; }
            if (cycle != 0) { Select(cycle); return; }
            if (ok)
            {
                if (Page == PannuPage.Move) { ChooseDestination(); return; }
                if (Battle.At(Cursor) is not { Enemy: false, Spent: false } u) return;
                _last = u.Id;
                Actor = u;
                Moves = Battle.Moves(u);
                Page = PannuPage.Move;
                return;
            }
            Cursor = Math.Clamp(Cursor % 13 + x, 0, 12) + 13 * Math.Clamp(Cursor / 13 + y, 0, 8);
            return;
        }
        if (Page == PannuPage.Target)
        {
            if (back) { ShowOrders(); return; }
            if (ok) { Commit(Targets[Choice].Id); return; }
            Choice = (Choice + Targets.Length + x + y + cycle) % Targets.Length;
            Cursor = TargetPosition(Targets[Choice]);
            return;
        }
        if (Options.Length == 0) return;
        int offset = (Page == PannuPage.Assign && (x + cycle) != 0) ? (x + cycle) * 7 : x + y + cycle;
        if (Math.Abs(offset) > 1) Choice = Math.Clamp(Choice + offset, 0, Options.Length - 1);
        else Choice = (Choice + offset + Options.Length) % Options.Length;
        if (!ok && !back && key != PannuKey.Menu) return;
        switch (Page)
        {
            case PannuPage.Briefing:
                if (back || ok && Choice == 3) Page = PannuPage.Closed;
                else if (ok && Choice == 0) { Battle.Deploy(); _last = 2; Select(1); }
                else if (ok && Choice == 1) List(PannuPage.Arrange, 0);
                else if (ok) Battle.Auto();
                break;
            case PannuPage.Assign:
                if (ok) Battle.Assign(Slot / 3, Slot % 3, PickedStar, PickedStar < 0 ? (CompanyClass)Choice : CompanyClass.Guard);
                List(PannuPage.Arrange, 0);
                break;
            case PannuPage.Order:
                if (back) { List(PannuPage.Move, 0); break; }
                if (!ok) break;
                _orderIndex = Choice;
                if (Order is ArmyOrder.Guard or ArmyOrder.Wait) { Commit(-1); break; }
                Targets = Battle.Companies.Where(v => PannuBattle.CanTarget(Actor!, Destination, Order, v)).ToArray();
                List(PannuPage.Target, 0);
                Cursor = TargetPosition(Targets[0]);
                break;
            case PannuPage.Menu:
                if (back || key == PannuKey.Menu || Choice == 0) { _last = (_last + 2) % 3; Select(1); }
                else if (Choice == 1) List(PannuPage.EndPhase, 0, "Keep playing", "End phase");
                else if (Choice == 2) { Fast = !Fast; Menu(2); }
                else List(PannuPage.Retreat, 0, "Keep fighting", "Withdraw");
                break;
            case PannuPage.EndPhase:
                if (ok && Choice == 1) { Battle.EndPhase(); Resolve(); }
                else if (back) Menu(1);
                else { _last = (_last + 2) % 3; Select(1); }
                break;
            case PannuPage.Retreat:
                if (ok && Choice == 1) Page = PannuPage.Closed;
                else Menu();
                break;
            case PannuPage.Result:
                if (Battle.State == BattleState.Victory)
                {
                    if (ok) { Accepted = true; Page = PannuPage.Closed; }
                }
                else if (back || ok && Choice == 1) Page = PannuPage.Closed;
                else if (ok) { Battle.Reset(); Brief(); }
                break;
        }
    }

    internal int TargetPosition(PannuCompany u) => u == Actor && Page is PannuPage.Order or PannuPage.Target ? Destination : u.Position;

    internal void Click(int x, int y)
    {
        if (Exchanging) { _exchange = 0; return; }
        if (Page == PannuPage.Arrange && x is >= 40 and < 916 && y is >= 242 and < 440)
        {
            Slot = ((x - 40) / 292) * 3 + (y - 242) / 66;
            Input(PannuKey.Ok);
        }
        else if (Page == PannuPage.Arrange && x >= 956) Input(PannuKey.Back);
        else if (Options.Length > 0 && x is >= 954 and < 1250 && y >= PannuView.OptionTop)
        {
            int index = FirstVisible + (y - PannuView.OptionTop) / PannuView.OptionStep;
            if (index < Options.Length && index < FirstVisible + 7) { Choice = index; Input(PannuKey.Ok); }
        }
        else if (x is >= PannuView.Left and < PannuView.Left + 13 * PannuView.Cell &&
            y is >= PannuView.Top and < PannuView.Top + 9 * PannuView.Cell)
        {
            int cell = (x - PannuView.Left) / PannuView.Cell + (y - PannuView.Top) / PannuView.Cell * 13;
            if (Page is PannuPage.Select or PannuPage.Move) { Cursor = cell; Input(PannuKey.Ok); }
            else if (Page == PannuPage.Target)
            {
                int i = Array.FindIndex(Targets, u => TargetPosition(u) == cell);
                if (i >= 0) { Choice = i; Input(PannuKey.Ok); }
            }
        }
    }
}

using System;
using System.Linq;
using StarsOfDestiny.Liberation;

namespace SuikodenRandomizer.AvatarPlugin;

internal abstract class PannuView
{
    internal const int Left = 64, Top = 80, Cell = 64, OptionTop = 166, OptionStep = 46;
    private const int Navy = 0x091524, Panel = 0x132943, Inset = 0x192f48, Gold = 0xffd572, Paper = 0xf5f1df;
    private const int Muted = 0xabc3d6, Sky = 0x83d9f9, Alert = 0xffaa8a, Green = 0x96edbc;
    protected abstract void Box(int x, int y, int w, int h, int color, float opacity = 1);
    protected abstract void Text(int x, int y, int width, string value, int size, int color, int lines = 1);
    protected abstract void Picture(int key, int x, int y, int w, int h);

    private void Edge(int x, int y, int w, int h, int color, int t = 2)
    {
        Box(x, y, w, t, color);
        Box(x, y + h - t, w, t, color);
        Box(x, y, t, h, color);
        Box(x + w - t, y, t, h, color);
    }

    private static string Trait(int star) => star < 0 ? "" : PannuCompany.Role(star).Trait == Talent.SoulEater
        ? "Soul Eater" : PannuCompany.Role(star).Trait.ToString();

    private void Line(int y, string s, int c = Paper, int size = 19, int lines = 1) => Text(958, y, 282, s, size, c, lines);

    internal void Paint(PannuController v, bool practice)
    {
        var b = v.Battle;
        Box(0, 0, 1280, 720, Navy);
        Box(0, 0, 1280, 62, Panel);
        Box(0, 61, 1280, 2, 0xa38c55);
        Text(32, 13, 360, "PANNU YAKUTA", 28, Gold);
        Text(327, 17, 577, "Take the gate at G2 or rout the defenders.", 21, Paper);
        string heading = b.State switch
        {
            BattleState.Formation => practice ? "PRACTICE     /     MUSTER" : "LIBERATION     /     MUSTER",
            BattleState.Victory => "VICTORY",
            BattleState.Defeat => "DEFEAT",
            _ => "ROUND " + b.Round + "     /     " + (b.State == BattleState.Player ? "LIBERATION" : "EMPIRE")
        };
        Text(948, 17, 302, heading, 19, b.State is BattleState.Empire or BattleState.Defeat ? Alert : Sky);
        Box(934, 80, 322, 576, Panel);
        Edge(934, 80, 322, 576, 0x33506b, 1);
        if (b.State == BattleState.Formation) Formation(v);
        else Field(v);
        PanelContent(v, practice);
        string tip = v.Page switch
        {
            PannuPage.Arrange => "Arrows / D-pad   Pick a slot       Confirm   Edit       Cancel   Done",
            PannuPage.Assign => "Up / Down   Browse       Left / Right   Page       Confirm   Assign       Cancel   Back",
            PannuPage.Select or PannuPage.Move => "Arrows / D-pad   Move cursor       Confirm   Select       Cancel   Back       Tab / RB   Next       Space / Menu   Orders",
            PannuPage.Enemy => "Confirm   Advance now       Space / Menu   Toggle speed",
            PannuPage.Target => "Arrows / D-pad   Change target       Confirm   Commit order       Cancel   Back",
            _ => "Arrows / D-pad   Choose       Enter / Confirm   Select       Esc / Cancel   Back"
        };
        if (v.Exchanging) { Exchange(v); tip = "Confirm   Skip exchange"; }
        Text(38, 676, 1210, tip, 18, Muted);
    }

    private void Exchange(PannuController v)
    {
        var b = v.Battle;
        var a = b.Companies[b.LastActor];
        var d = b.Companies[b.LastTarget];
        Box(0, 63, 1280, 602, Navy, .50f);
        Box(230, 219, 820, 256, Navy);
        Edge(230, 219, 820, 256, Gold);
        int approach = (int)(40 * Math.Sin(Math.Min(1, v.Progress * 2) * Math.PI));
        int recoil = v.Progress is > .26 and < .39 ? 10 : 0;
        void DrawUnit(PannuCompany u, int x)
        {
            Picture(u.Id == 3 ? 11 : (int)u.Class + (u.Enemy ? 6 : 1), x, 279, 96, 96);
            for (int i = 0; i < 2; i++) Box(x + 7 + 43 * i, 378, 39, 7, 2 - u.Wounds > i ? u.Enemy ? Alert : Sky : 0x374b60);
        }
        Text(283, 243, 328, a.Name, 23, a.Enemy ? Alert : Sky);
        Text(719, 243, 313, d.Name, 23, d.Enemy ? Alert : Sky);
        DrawUnit(a, 357 + approach);
        DrawUnit(d, 804 + recoil);
        Text(558, 314, 170, v.Progress < .25 ? "Engaging" : !d.Active || !a.Active ? "Withdrawn" : "Exchange", 23, Gold);
        Text(265, 402, 760, b.Report, 19, Paper, 2);
    }

    private void Formation(PannuController v)
    {
        var b = v.Battle;
        Text(40, 91, 875, "Liberation Army", 32, Paper);
        Text(40, 142, 870, "One leader and up to two aides. A company withdraws after two wounds.", 21, Muted);
        for (int i = 0; i < 3; i++)
        {
            int x = 40 + i * 292;
            var u = b.Companies[i];
            Box(x, 198, 280, 359, Panel);
            Text(x + 14, 206, 254, (i + 1) + "    " + u.Class + "    /    " + PannuBattle.Label(u.Position), 19, Gold);
            for (int j = 0; j < 3; j++)
            {
                int y = 242 + j * 66, id = u.Stars[j];
                bool focus = v.Page is PannuPage.Arrange or PannuPage.Assign && v.Slot == i * 3 + j;
                Box(x + 6, y, 268, 63, focus ? 0x355574 : Inset);
                if (focus) Edge(x + 6, y, 268, 63, Gold);
                if (id >= 0 || j == 0)
                    Picture(1 + (int)(id < 0 ? u.Volunteer : PannuCompany.Role(id).Class), x + 11, y + 8, 46, 46);
                string who = id >= 0 ? PannuCompany.StarName(id) : j == 0 ? "Volunteer" : "Empty";
                Text(x + 62, y + 6, 205, who, 19, Paper);
                string trait = Trait(id);
                if (id >= 0 && u.Stars.Take(j).Any(a => Trait(a) == trait)) trait += " (duplicate)";
                Text(x + 62, y + 33, 205, (j == 0 ? "Lead" : "Aide") + (id < 0 ? "" : "  /  " + trait), 15, Muted);
            }
            Text(x + 18, 464, 249, "Attack " + u.Attack + "      Defense " + u.Defense, 19, Paper);
            Text(x + 18, 501, 249, "Move " + u.Move + "       Range " + u.Range, 19, Sky);
        }
        Text(40, 580, 875, "“The two bridges lead to the same gate. We only need one.”", 22, Gold);
        Text(40, 620, 875, b.Roster.Contains(4) ? "Kirkis" : "Liberation officer", 17, Muted);
    }

    private void Field(PannuController v)
    {
        var b = v.Battle;
        Picture(0, Left, Top, 832, 576);
        Edge(Left - 2, Top - 2, 836, 580, 0xb69c60);
        for (int i = 0; i < 13; i++) Text(Left + 25 + i * Cell, 62, 26, ((char)('A' + i)).ToString(), 14, Muted);
        for (int i = 0; i < 9; i++) Text(31, Top + 20 + i * Cell, 26, (i + 1).ToString(), 17, Muted);
        for (int i = 0; i < PannuBattle.Size; i++)
        {
            int x = Left + i % 13 * Cell, y = Top + i / 13 * Cell;
            if (v.Page == PannuPage.Move && v.Moves.Contains(i))
            {
                Box(x + 1, y + 1, Cell - 1, Cell - 1, 0x198be7, .48f);
                Edge(x + 2, y + 2, Cell - 4, Cell - 4, 0x9be0ff, 1);
            }
            if (v.Page == PannuPage.Target && v.Targets.Any(u => v.TargetPosition(u) == i))
                Edge(x + 3, y + 3, 58, 58, Alert, 4);
            if (i == PannuBattle.Gate || b.Round <= 2 && i == b.AdvanceBridge) Edge(x + 2, y + 2, 61, 61, Gold, 3);
        }
        foreach (var u in b.Companies)
        {
            if (!u.Active) continue;
            int p = v.TargetPosition(u);
            int x = Left + p % 13 * Cell, y = Top + p / 13 * Cell;
            int sprite = u.Id == 3 ? 11 : (int)u.Class + (u.Enemy ? 6 : 1);
            Picture(sprite, x + 6, y + 1, 52, 52);
            if (u.Spent && !u.Enemy) Box(x + 1, y + 1, 63, 62, Navy, .42f);
            Box(x + 9, y + 51, 46, 10, Navy);
            for (int n = 0; n < 2 - u.Wounds; n++)
                Box(x + 11 + n * 22, y + 53, 20, 6, u.Enemy ? 0xff755c : 0x67d6ff);
            if (u.Guarding) { Box(x + 49, y + 2, 14, 16, Navy); Text(x + 50, y + 1, 14, "G", 13, Gold); }
            if (u.Inspired) Text(x + 2, y + 2, 16, "+", 18, Paper);
        }
        if (v.Page is PannuPage.Select or PannuPage.Move or PannuPage.Target or PannuPage.Order or PannuPage.Enemy)
        {
            int x = Left + v.Cursor % 13 * Cell, y = Top + v.Cursor / 13 * Cell;
            Edge(x, y, 64, 64, 0x44351a, 5);
            Edge(x + 1, y + 1, 62, 62, 0xffed97, 3);
        }
    }

    private void PanelContent(PannuController v, bool practice)
    {
        var b = v.Battle;
        bool won = b.State == BattleState.Victory;
        string action = v.Page switch
        {
            PannuPage.Briefing => "Battle orders",
            PannuPage.Arrange => "Formation",
            PannuPage.Assign => v.Slot % 3 == 0 ? "Choose leader" : "Choose aide",
            PannuPage.Select => "Select company",
            PannuPage.Move => "Move company",
            PannuPage.Order => "Choose action",
            PannuPage.Target => "Choose target",
            PannuPage.Enemy => FastLabel(v.Fast),
            PannuPage.EndPhase => "End this phase?",
            PannuPage.Retreat => "Leave the field?",
            PannuPage.Result => won ? "Pannu Yakuta falls" : "Army withdrawn",
            _ => "Command"
        };
        Line(96, action, Gold, 23);
        string subtitle = v.Page switch
        {
            PannuPage.Assign => (v.Choice + 1) + " / " + v.Options.Length + "    [ ] = assigned team",
            PannuPage.Arrange => "Company " + (v.Slot / 3 + 1),
            PannuPage.Briefing => b.Roster.Count + " Stars available",
            PannuPage.Result => won ? b.GateTaken ? "Gate captured" : "Garrison defeated" : "No recruits lost",
            _ => "Round " + b.Round + "     /     Gate G2"
        };
        Line(132, subtitle, Muted, 16);
        for (int i = v.FirstVisible; i < Math.Min(v.Options.Length, v.FirstVisible + 7); i++)
        {
            int y = OptionTop + (i - v.FirstVisible) * OptionStep;
            bool active = i == v.Choice;
            Box(950, y, 290, OptionStep - 4, active ? Gold : 0x1f3c55);
            Text(965, y + 8, 268, v.Options[i], 19, active ? Navy : Paper);
        }
        switch (v.Page)
        {
            case PannuPage.Briefing:
                Line(378, "The bridge guard", Sky);
                Line(414, b.Report, Paper, 19, 3);
                Line(527, "Take G2 with any company or defeat all three defenders. Kwanda survives either way.", Muted, 18, 5);
                return;
            case PannuPage.Arrange:
                Line(179, "Select a slot to assign a Star. Selecting a Star already in use swaps their position.", Paper, 19, 6);
                Line(343, "A leader sets the class. Everyone contributes one trait. Duplicates do not stack.", Muted, 18, 5);
                Line(525, "Cancel to finish", Gold);
                return;
            case PannuPage.Assign:
                if (v.PickedStar >= 0)
                {
                    var r = PannuCompany.Role(v.PickedStar);
                    Line(501, r.Class + " / " + Trait(v.PickedStar), Gold);
                    Line(544, Explain(r.Trait), Muted, 18, 4);
                }
                else Line(510, "Choose a volunteer class or leave an aide slot empty.", Muted, 18, 4);
                return;
            case PannuPage.Result:
                Line(292, b.Report, Muted, 18, 5);
                Line(455, won ? practice ? "Victory in practice. Continue to play again with the same seed."
                    : "The dwarves break the Burning Mirror. Confirm again on the field to proceed to the Dragon."
                    : "Your companies can regroup and try again. No wounds carry over.", Paper, 19, 6);
                return;
            case PannuPage.EndPhase:
                int ready = b.Companies.Count(u => !u.Enemy && u.Active && !u.Spent);
                Line(302, ready == 1 ? "One company can still act. It will wait if you end the phase."
                    : ready + " companies can still act. They will wait if you end the phase.", Paper, 19, 5);
                return;
            case PannuPage.Menu:
            case PannuPage.Retreat:
                Line(427, v.Page == PannuPage.Menu ? "Ending the phase sets all unused companies to Wait."
                    : "Withdraw without claiming the gate. You can return and deploy again.", Muted, 19, 5);
                return;
            case PannuPage.Order:
                Line(506, Describe(v.Orders[v.Choice]), Muted, 18, 5);
                return;
            case PannuPage.Target:
                var a = v.Actor!;
                var d = v.Targets[v.Choice];
                Line(174, a.Name, Sky, 21);
                Line(213, "From " + PannuBattle.Label(v.Destination) + "   /   " + (v.Order == ArmyOrder.SoulEater ? "Soul Eater" : v.Order.ToString()));
                Line(278, d.Name, d.Enemy ? Alert : Green, 21);
                Line(314, PannuBattle.Label(v.Cursor) + "    " + d.Class + "    " + d.Wounds + "/2 wounds", Paper, 17);
                if (v.Order == ArmyOrder.Attack)
                {
                    int reply = b.Chance(d, d.Position, a, v.Destination, true);
                    Line(382, "Hit    " + b.Chance(a, v.Destination, d, d.Position) + "%", Green, 24);
                    Line(428, reply == 0 ? "No reply" : "Reply    " + reply + "% if able", reply > 0 ? Alert : Muted, 19);
                }
                else Line(381, Describe(v.Order), Muted, 18, 4);
                Line(553, "Confirm to commit", Gold);
                Line(593, "Cancel to change orders", Muted, 17);
                return;
        }
        var u = b.At(v.Cursor);
        string terrain = PannuBattle.Tile(v.Cursor) switch
        {
            '#' => "Wall",
            'G' => "Gate",
            'B' => "Bridge",
            '~' => "River",
            'T' => "Woods",
            '=' => "Road",
            _ => "Grass"
        };
        Line(179, PannuBattle.Label(v.Cursor) + "     " + terrain, Paper, 22);
        if (u != null)
        {
            Line(224, u.Name, u.Enemy ? Alert : Sky, 22);
            Line(260, u.Class + "    /    " + (u.Spent ? "Acted" : "Ready") + "    /    " + u.Wounds + " wounds", Muted, 17);
            Line(298, "Attack " + u.Attack + "       Defense " + u.Defense);
            Line(331, "Move " + u.Move + "        Range " + u.Range);
            Line(366, u.Replied ? "No reply left" : "Reply available", Muted, 17);
        }
        else Line(232, terrain switch
        {
            "Wall" or "River" => "Impassable.",
            "Woods" => "Cover reduces hit chance by 15 points. Movement cost depends on class.",
            "Gate" => "Finish an action here to win.",
            _ => "Costs one movement point."
        }, Muted, 18, 4);
        if (v.Actor != null)
            Line(420, v.Actor.Name + (v.Moves.Contains(v.Cursor) ? " can move here." : " cannot stop here."), Gold, 18, 3);
        else if (b.Round < 3) Line(420, "Advance on " + PannuBattle.Label(b.AdvanceBridge) + " in round 2.", Gold, 18, 2);
        Box(958, 492, 270, 1, 0x40546b);
        Line(508, b.Report, Paper, 18, 5);
    }

    private static string FastLabel(bool fast) => fast ? "Empire   /   Fast" : "Empire moves";
    private static string Describe(ArmyOrder order) => order switch
    {
        ArmyOrder.Attack => "Preview hit and reply chances before confirming.",
        ArmyOrder.Guard => "Reduce incoming hit chances by 20 points this round.",
        ArmyOrder.Wait => "End this move without attacking.",
        _ => Explain(PannuBattle.Skill(order))
    };
    private static string Explain(Talent trait) => trait switch
    {
        Talent.Bulwark => "Passive. Adds one defense.",
        Talent.Rally => "Passive. Adds one attack.",
        Talent.Focus => "Add 10 percentage points to hit chance when attacking without moving.",
        Talent.Mend => "Once. Heal one wound within two squares, including your own.",
        Talent.Gale => "Once. Give another ready ally within two squares two extra movement points.",
        Talent.Feint => "Once. Suppress an enemy reply within three squares this round.",
        _ => "Once. Inflict one wound within two squares without a reply."
    };
}

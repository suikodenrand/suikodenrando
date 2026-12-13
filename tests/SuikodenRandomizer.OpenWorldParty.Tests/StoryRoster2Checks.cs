extern alias GSD2;

using System;
using System.Linq;
using System.IO;
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Discovery;
using SuikodenRandomizer.Core.Suikoden2;
using SuikodenRandomizer.Suikoden2Plugin;

namespace SuikodenRandomizer.Suikoden2Plugin
{
    internal sealed partial class Gsd2Runtime
    {
        internal static Gsd2Runtime? Current;
        internal bool IsActive = true;
        internal Gsd2AvatarProfile Profile = Gsd2AvatarProfile.Create("native-story-roster", false);
        private static string BindingPath(string identity) => Path.Combine(ToranCampaign.BindingDirectory, identity + ".json");
        partial void ResetStoryRules();
        partial void BeginStoryRules();
        partial void SaveStoryRules(string identity);
        partial void RestoreStoryRules(string identity);
        static partial void RequireNoOrphanedStoryRules(string identity);
        internal void StartStory() => BeginStoryRules();
        internal void SaveStory(string identity) => SaveStoryRules(identity);
        internal void LoadStory(string identity) => RestoreStoryRules(identity);
        internal int MapDisplayId(int role) => role;
        internal void Trace(string text) { }
    }

    internal static class Gsd2Plugin
    {
        internal static StoryRandomizerRules StoryRules { get; set; } = StoryRandomizerRules.Original;
    }
}

internal static class StoryRoster2Checks
{
    private static void Require(bool valid, string text)
    {
        if (!valid) throw new InvalidOperationException(text);
    }
    internal static void Run()
    {
        var run = Gsd2Runtime.Current = new();
        const string seed = "native-story-roster";
        void NewShuffle()
        {
            run.Profile = Gsd2AvatarProfile.Create(seed, Gsd2Plugin.StoryRules.IncludeHeroInNewShuffle(requested: true));
            run.StartStory();
        }
        NewShuffle();
        run.SaveStory("ordinary-s2");
        Require(run.Profile.IncludesProtagonist && run.StoryRoster is null, "Ordinary Shuffle did not honor Include Riou or enabled permanent losses.");
        Gsd2Plugin.StoryRules = new(OpenWorldFeatures.None, true, 1, 1, false);
        NewShuffle();
        Require(!run.Profile.IncludesProtagonist && run.Profile.GetDonor(Gsd2CharacterCatalog.ProtagonistId) == Gsd2CharacterCatalog.ProtagonistId,
            "Permanent Death shuffled Riou.");
        string lossFingerprint = run.Profile.Fingerprint;
        var game = GSD2.OldSrcBase.game_work = new();
        var battle = GSD2.BattleManager.Instance.battle_work;
        battle.player_kazu = 4;
        battle.pm_data = [new() { chara_id = 1, dead_flg = 1 }, new() { party_player_no = 1, chara_id = 2, dead_flg = 1 },
            new() { party_player_no = 2, chara_id = 3 }, new() { party_player_no = 3, chara_id = 80, dead_flg = 1 },
            new() { party_player_no = 1, chara_id = 5, dead_flg = 1 }];
        GSD2.G2_SYS.Recruits = [2, 3, 4, 5, 9];
        GSD2.G2_SYS.Locked = [2];
        Gsd2StoryParty.CaptureCasualties();
        Gsd2StoryParty.CaptureCasualties();
        Require(run.StoryRoster!.Lost.SequenceEqual([2]) && !Gsd2StoryParty.CanAdd(run, 9),
            "A protected actor, enemy or convoy member was treated as an available/dead fighter.");
        Gsd2StoryParty.RemoveFallen();
        Require(game.party_data.party_cha_no[1] == 2 && game.chara_data.c_varia_dat[2].now_hp == 0,
            "A required actor was removed or revived after battle.");
        GSD2.G2_SYS.Locked.Clear(); Gsd2StoryParty.RemoveFallen();
        Require(game.party_data.party_cha_no[1] == 0 && !Gsd2StoryParty.CanAdd(run, 2) && Gsd2StoryParty.CanAdd(run, 4),
            "The casualty or native reserve filter failed.");
        run.SaveStory("two");
        Gsd2Plugin.StoryRules = StoryRandomizerRules.Original;
        NewShuffle();
        run.LoadStory("ordinary-s2");
        Require(run.StoryRoster is null, "An ordinary save acquired the loss roster.");
        run.Profile = Gsd2AvatarProfile.Create(seed, false);
        Require(run.Profile.Fingerprint == lossFingerprint, "The fixed-Riou binding differs from legacy Nuzlocke.");
        run.LoadStory("two");
        Require(run.StoryRoster!.Lost.Contains(2), "Reload with Permanent Death off lost the saved casualty ledger.");
        run.SaveStory("legacy-resaved-s2");
        Require(StoryRandomizerRules.Load(ToranCampaign.BindingDirectory, "legacy-resaved-s2", lossFingerprint, seed).PermanentLosses,
            "Saving a loaded Nuzlocke campaign used the current preference.");

        var map = new GSD2.MACHICON { ano = 2, vno = 4, mno = 3, memtyp = 1, comcon = new() };
        Gsd2StoryPartyMenu.Begin(map.comcon);
        bool Frame(uint buttons)
        {
            UnityEngine.Time.frameCount++;
            GSD2.OldSrcBase.sys_work.pad_trg = buttons;
            return Gsd2StoryPartyMenu.Frame(map);
        }
        Require(Frame(GSD2.g2_pad_h.P1_SELECT), "The roster opened in an ordinary town room.");
        Gsd2RosterRooms.NoteSave(map);
        Require(!Frame(GSD2.g2_pad_h.P1_SELECT), "Could not open the roster at a save point.");
        Require(!Gsd2StoryPartyMenu.Frame(map), "A second native tick consumed the same toggle twice.");
        Require(!Frame(GSD2.g2_pad_h.P1_OK) && !game.party_data.party_cha_no.Contains((byte)3), "Could not remove a living fighter.");
        Require(!Frame(GSD2.g2_pad_h.P1_DOWN) && !Frame(GSD2.g2_pad_h.P1_OK) && !Frame(0),
            "Native controller selection or party loading failed.");
        Require(game.party_data.party_cha_no.Take(6).Count(role => role is > 1 and < 80) == 1 &&
            !game.party_data.party_cha_no.Contains((byte)2) && game.party_data.party_cha_no[6] == 9, "Lost role recalled or convoy slot changed.");
        Require(!Frame(GSD2.g2_pad_h.P1_CANCEL) && Frame(0), "Closing the roster failed to restore native formation control.");
        map.mno++;
        map.mdat = new() { name = "wk" };
        Require(Gsd2RosterRooms.Allows(map), "World map asset was rejected.");
        map.mdat.name = "vk01";
        Require(!Gsd2RosterRooms.Allows(map), "A neighboring ordinary room was admitted.");
        map.mdat.name = "vb14"; map.mno = 2;
        Require(Gsd2RosterRooms.Allows(map), "Original inn did not allow roster changes on the first visit.");
        map.mno = 1;
        Require(!Gsd2RosterRooms.Allows(map), "A neighboring inn room was admitted.");
        map.mdat.name = "vc13"; map.mno = 6;
        Require(Gsd2RosterRooms.Allows(map), "A standalone save point did not allow roster changes on first visit.");
        run.StartStoryRoster();
        Require(run.StoryRoster!.Lost.Count == 0, "A second S2 campaign inherited losses.");
        Gsd2Runtime.Current = null;
    }
}

namespace UnityEngine.InputSystem
{
    public class Key { public bool wasPressedThisFrame; }
    public class Keyboard { public static Keyboard? current; public Key rKey = new(); }
}
namespace UnityEngine
{
    public struct Rect(float x, float y, float width, float height)
    {
        public float x = x, y = y, width = width, height = height;
    }
    public struct Color { public Color(float r, float g, float b, float a) { } public static Color white => new(); }
    public static class Time { public static int frameCount = 26; public static double realtimeSinceStartupAsDouble; }
    public static class Screen { public static int width => 1280; public static int height => 720; }
    public static class Texture2D { public static object whiteTexture => new(); }
    public static class GUIContent { public static string Temp(string text) => text; }
    public class GUIStyle
    {
        public int fontSize;
        public bool wordWrap;
        public class State { public Color textColor; }
        public State normal = new();
        public float CalcHeight(string text, int width) => 20;
    }
    public static class GUI
    {
        public static Color color;
        public static void DrawTexture(Rect box, object texture) { }
        public static void Label(Rect box, string text, GUIStyle style) { }
    }
}

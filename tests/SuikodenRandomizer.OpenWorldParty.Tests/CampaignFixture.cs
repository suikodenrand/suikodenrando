using System;
using System.Collections.Generic;
using System.Linq;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin;

internal sealed partial class AvatarRuntime
{
    internal static AvatarRuntime? Current;
    internal AvatarShuffleCampaignState State = AvatarShuffleCampaignState.CreateUnbound();
    internal static string Folder => ToranCampaign.BindingDirectory;
    private FixedRosterProfile? _fixedProfile;
    private readonly string _fixedSeed = "fixture-fixed";
    internal bool IsFixedRoster => _fixedProfile is not null;
    internal void UseFixedRoster() => _fixedProfile = FixedRosterProfile.CreateRandom(_fixedSeed);
    internal ToranCampaign? Discovery => ToranPrivateSlots.DiscoveryPlayer ? ToranCampaign.Current : null;
    internal string CampaignFingerprint => _fixedProfile?.Fingerprint ?? Profile.Fingerprint;
    partial void BeginStoryRules();
    partial void SaveStoryRules(string identity);
    partial void RestoreStoryRules(string identity);
    static partial void RequireNoOrphanedStoryRules(string identity);
    internal void StartStory()
    {
        State = AvatarShuffleCampaignState.CreateNew(Profile);
        State.ApplyNewGame(() => true);
        ResetStoryRules();
        BeginStoryRules();
    }
    internal void SaveStory(string identity) => SaveStoryRules(identity);
    internal void LoadStory(string identity) => RestoreStoryRules(identity);
    internal static void CheckUnbound(string identity) => RequireNoOrphanedStoryRules(identity);
    internal bool TreasureActive;
    internal SuikodenRandomizer.Core.Treasure.TreasureShuffleProfile? TreasureProfile;
}
internal static class AvatarPlugin
{
    internal static StoryRandomizerRules StoryRules { get; set; } = StoryRandomizerRules.Original;
}

internal static class ProfileSaveDirectory
{
    internal static string? Profile { get; set; }
}

internal static class ToranPrivateSlots
{
    internal static bool PrivatePlayer => false;
    internal static bool DiscoveryPlayer { get; set; }
}
internal static class ToranDiscoveryChest
{
    internal static void CreditKeyChest(ToranCampaign run, SuikodenRandomizer.Core.Treasure.TreasureChest chest)
        => run.CreditedChests.Add(chest.LocationId);
    internal static bool BytesMatch(IReadOnlyList<byte>? actual, IReadOnlyList<byte> expected) =>
        actual != null && actual.SequenceEqual(expected);
}

internal sealed class ToranCampaign
{
    internal StarsOfDestiny.Liberation.Session? Liberation { get; set; }
    internal static string BindingDirectory { get; set; } = "";
    internal static ToranCampaign? Current { get; set; }
    internal int SealMask { get; set; }
    internal GAME_WORK? LastSoulSync { get; private set; }
    internal void SyncSoulEater(GAME_WORK game, bool announce = false) => LastSoulSync = game;
    internal LiberationSealPlan Seals { get; set; } = new("test-roster");
    internal EscapeTalismanState? Talisman { get; set; }
    internal bool TalismanRestoring { get; set; }
    internal EscapeRegion TalismanRegion { get; set; }
    internal List<string> Dialogue { get; } = new();
    internal OpenWorldOptions Options { get; set; } = new(recruitmentMode: OpenWorldRecruitmentMode.Nuzlocke);
    internal AvatarRuntime Runtime { get; } = new();
    internal BossFixture Boss { get; } = new();
    internal (byte Area, ushort X, ushort Y)? ParkedAirship { get; set; }
    internal List<string> Notices { get; } = new();
    internal List<string> ArrowNotices { get; } = new();
    internal List<string> CreditedChests { get; } = new();
    internal void Notify(string text, bool arrows = false)
    {
        Notices.Add(text);
        if (arrows) ArrowNotices.Add(text);
    }
}
internal static class ToranNativeDialogue { internal static bool OwnsInput => false; }

internal sealed class BossFixture
{
    internal int RecoveredWipes { get; private set; }
    internal void OnRecoveredWipe() => RecoveredWipes++;
}

internal sealed partial class AvatarRuntime
{
    internal AvatarShuffleProfile Profile { get; set; } = AvatarShuffleProfile.CreateOpenWorld("test-roster", true);
    internal bool IsActive { get; set; } = true;
    internal int MapDisplayId(int role) => Profile.GetDonor(role);
    internal int MissingProxy = -1, MissingArtwork = -1;
    internal PLAYER_DATA? ProxyFor(int role) => IsActive && role != MissingProxy && Profile.IsRole(role)
        ? new() { chara_id = role, field_data = new() { opd_data = new(MapDisplayId(role)) } } : null;
    internal bool TryGetOriginal(int id, out PLAYER_DATA data)
    {
        data = new() { chara_id = id, field_data = new() { opd_data = new(id) } };
        return id != MissingArtwork;
    }
    internal IReadOnlyList<int> ActiveResidentSlots()
    {
        var party = OldSrcBase.game_work.party_data;
        return AvatarPartyLayout.GetActiveResidentSlots(party.chara_code.Select(id => (int)id).ToArray(),
            party.narabi.Select(slot => (int)slot).ToArray(), party.player_kazu);
    }
    internal bool EnsureProxy(string reason, bool required, bool force) => true;
    internal void Trace(string text) { }
    internal void Fail(string text) => throw new InvalidOperationException(text);
}
internal static class AvatarNativeData
{
    internal static PLAYER_BASE FindBase(int role) => OldSrcBase.game_work.player_base.Single(fighter => fighter.chara_no == role);
    internal static PLAYER_BASE CloneBase(PLAYER_BASE source)
    {
        var target = new PLAYER_BASE();
        CopyBase(source, target);
        return target;
    }
    internal static void CopyBase(PLAYER_BASE source, PLAYER_BASE target)
    {
        (target.chara_no, target.level, target.exp, target.hp, target.max_hp, target.status) =
            (source.chara_no, source.level, source.exp, source.hp, source.max_hp, source.status);
        target.magic_point = source.magic_point.ToArray();
    }
    internal static string Fingerprint(PLAYER_BASE value) =>
        $"{value.chara_no}/{value.level}/{value.exp}/{value.hp}/{value.max_hp}/{value.status}/{string.Join(',', value.magic_point)}";
}

namespace SuikodenRandomizer.Shared
{
    public enum ActiveGame { None, Gsd1, Gsd2 }
    public class Router { public ActiveGame CurrentGame; }
}
namespace SuikodenRandomizer.Unified
{
    public static class UnifiedPlugin { public static readonly Shared.Router Router = new(); }
}
namespace SuikodenRandomizer.AvatarPlugin
{
    using SuikodenRandomizer.Core.Avatars;

    public class AvatarRuntime
    {
        public static AvatarRuntime Current = new();
        public bool IsAdmitted = true, ScreenPreviewDismissed;
        public bool IsActive = true, IsFixedRoster, HasProxy = true;
        public object Discovery, Survey;
        public int Lead = 17;
        public AvatarRuntime State => this;
        public record struct FirstProfile(bool IsOpenWorld, bool IncludesTir, string Fingerprint)
        {
            public bool IsRole(int role) => role == 8 ? IncludesTir : Current.IsRole(role);
            public int GetDonor(int role) => role == 8
                ? (IncludesTir ? Current.Lead : role) : Current.Assignments.GetValueOrDefault(role, role);
            public string ProfileId { get; init; } = IncludesTir
                ? AvatarShuffleProfile.IncludeTirProfileId : AvatarShuffleProfile.CurrentProfileId;
            public static implicit operator FirstProfile((bool, bool) p) => new(p.Item1, p.Item2, "first");
        }
        public FirstProfile Profile = (false, true);
        public readonly Dictionary<int, int> Assignments = new();
        public bool IsRole(int role) => Assignments.ContainsKey(role);
        public int MapDisplayId(int role) => IsActive ? Profile.GetDonor(role) : role;
        public object ProxyFor(int role) => HasProxy && role == 8 ? this : null;
    }
    public static class Gsd1ShuffleMovement
    {
        public static bool Active, Ready = true;
        public static readonly OPD_DATA Walk = new(), Run = new();
        public static void EnableAtlas() => Active = true;
        public static bool TryGetViews(AvatarRuntime runtime, out IntPtr walk, out IntPtr dash)
        {
            walk = Active && Ready ? Walk.Pointer : IntPtr.Zero;
            dash = Active && Ready ? Run.Pointer : IntPtr.Zero;
            return walk != IntPtr.Zero;
        }
    }
}
namespace SuikodenRandomizer.Suikoden2Plugin
{
    public class Gsd2Runtime
    {
        public static Gsd2Runtime Current = new();
        public bool IsAdmitted = true;
        private bool _tablesReady = true;
        public bool IsActive
        {
            get => _tablesReady && Gsd2Graphics.IsReady;
            set => _tablesReady = value;
        }
        public int Lead = 2;
        public record struct SecondProfile(string Mode, bool IncludesProtagonist, string Fingerprint)
        {
            public bool IsRole(int role) => role == 1 ? IncludesProtagonist : Current.IsRole(role);
            public int GetDonor(int role) => role == 1
                ? (IncludesProtagonist ? Current.Lead : role) : Current.Assignments.GetValueOrDefault(role, role);
            public static implicit operator SecondProfile((string, bool) p) => new(p.Item1, p.Item2, "second");
        }
        public SecondProfile Profile = ("Shuffle", true);
        public readonly Dictionary<int, int> Assignments = new();
        public bool IsRole(int role) => Assignments.ContainsKey(role);
        public int MapDisplayId(int role) => _tablesReady ? Profile.GetDonor(role) : role;
    }
    public static class Gsd2Graphics
    {
        public static OPD_DATA Walk = new(), Run = new();
        public static bool IsReady = true, HasWalkView = true;
        public static OPD_DATA ProjectedHeroWalk() => IsReady && HasWalkView ? Walk : null;
    }
    public static class Gsd2NpcDirectionAdapters
    {
        public static bool Active, Eight = true;
        public static void EnableAtlasTiming() => Active = true;
        public static bool EightWay(OPD_DATA bank) => Eight && bank == Gsd2Graphics.Walk;
        public static OPD_DATA Dash(OPD_DATA bank) => Gsd2Graphics.Run;
    }
}

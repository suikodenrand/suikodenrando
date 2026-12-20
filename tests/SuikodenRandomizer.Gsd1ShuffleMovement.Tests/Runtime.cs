namespace SuikodenRandomizer.Core
{
    internal static class CombatCatalog { internal const int TirId = 8; }
}

namespace SuikodenRandomizer.AvatarPlugin
{
    internal sealed record Profile(bool IsOpenWorld = false, bool IncludesTir = true);
    internal sealed class Campaign { internal Profile? Profile = new(); }
    internal sealed class AvatarRuntime
    {
        internal static AvatarRuntime? Current;
        internal Campaign State = new();
        internal bool IsActive = true, IsFixedRoster;
        internal int Actor;
        internal PLAYER_DATA? Proxy, Original;
        internal int MapDisplayId(int id) => id == Core.CombatCatalog.TirId ? Actor : id;
        internal PLAYER_DATA? ProxyFor(int id) => id == Core.CombatCatalog.TirId ? Proxy : null;
        internal bool TryGetOriginal(int id, out PLAYER_DATA? original)
        {
            original = id == Actor ? Original : null;
            return original is not null;
        }
        internal void Trace(string message) { }
    }
}

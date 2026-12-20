#nullable enable
using SuikodenRandomizer.AvatarPlugin;
using SuikodenRandomizer.Core.Avatars;
using SuikodenRandomizer.Core.Suikoden2;
using SuikodenRandomizer.Shared;
using SuikodenRandomizer.Suikoden2Plugin;
using SuikodenRandomizer.Unified;

internal static class ScreenAssignmentChecks
{
    internal static void Run()
    {
        var router = UnifiedPlugin.Router;
        var previous = (router.CurrentGame, AvatarRuntime.Current, Gsd2Runtime.Current);
        var first = AvatarRuntime.Current = new() { IsActive = false, HasProxy = false };
        var second = Gsd2Runtime.Current = new() { IsActive = false };
        int checks = 0;
        void Expect(int game, int role, int expected)
        {
            int actor = ShuffleAnimationContext.ScreenActor(game, role);
            if (actor != expected)
                throw new InvalidOperationException($"Screen assignment S{game} role {role}: expected {expected}, got {actor}.");
            checks++;
        }
        void Session(int game, string? fingerprint)
        {
            if (ShuffleAnimationContext.ScreenSession(out int active) != fingerprint || active != game ||
                ShuffleAnimationContext.StorySession(out _) != null || ShuffleAnimationContext.TryGetLead(out _, out _, out _, out _))
                throw new InvalidOperationException("Admitted screen and active field sessions were confused.");
            checks++;
        }
        try
        {
            router.CurrentGame = ActiveGame.None;
            Session(0, null);
            Expect(1, 8, -1);
            Expect(2, 1, -1);
            // Replace the admitted snapshot while both field views remain
            // unavailable. Exercise actor zero, self rolls and reverse swaps.
            foreach (string seed in new[] { "18", "23", "51", "2313", "8868" })
            {
                var one = AvatarShuffleProfile.Create(seed, true);
                var two = Gsd2AvatarProfile.Create(seed, true);
                router.CurrentGame = ActiveGame.Gsd1;
                first.Profile = new(false, true, one.Fingerprint);
                first.Lead = one.GetDonor(8);
                foreach (var pair in one.Assignments) first.Assignments[pair.Key] = pair.Value;
                Expect(2, 1, -1);
                Session(1, one.Fingerprint);
                foreach (var pair in one.Assignments) Expect(1, pair.Key, pair.Value);
                first.ScreenPreviewDismissed = true;
                Session(0, null);
                Expect(1, 8, -1);
                first.ScreenPreviewDismissed = false;
                first.IsAdmitted = false;
                Session(0, null);
                Expect(1, 8, -1);
                first.IsAdmitted = true;
                router.CurrentGame = ActiveGame.Gsd2;
                second.Profile = new("Shuffle", true, two.Fingerprint);
                second.Lead = two.GetDonor(1);
                foreach (var pair in two.Assignments) second.Assignments[pair.Key] = pair.Value;
                Expect(1, 8, -1);
                Session(2, two.Fingerprint);
                foreach (var pair in two.Assignments) Expect(2, pair.Key, pair.Value);
                second.IsAdmitted = false;
                Session(0, null);
                Expect(2, 1, -1);
                second.IsAdmitted = true;
            }
            second.Profile = ("Shuffle", false);
            Expect(2, 1, 1);
            Expect(2, 0, -1);
            Expect(2, 80, -1);
            second.Profile = ("Fixed", true);
            Expect(2, 1, -1);
            router.CurrentGame = ActiveGame.Gsd1;
            first.Profile = (false, false);
            Expect(1, 8, 8);
            Expect(1, -1, -1);
            Expect(1, 108, -1);
            first.Profile = (true, true);
            Expect(1, 8, -1);
            first.Profile = (false, true);
            first.Survey = new object();
            Expect(1, 8, -1);
            first.Survey = null;
            first.Discovery = new object();
            Expect(1, 8, -1);
            first.Discovery = null;
            first.IsFixedRoster = true;
            Expect(1, 8, -1);
            Expect(0, 8, -1);
            Console.WriteLine($"{checks} pre-field screen assignments and session boundary checks passed.");
        }
        finally
        {
            (router.CurrentGame, AvatarRuntime.Current, Gsd2Runtime.Current) = previous;
        }
    }
}

using System;

public sealed class Default_c
{
    public static Func<GAME_WORK>? Build;
    public GAME_WORK default_data { get; } = Build?.Invoke() ?? throw new InvalidOperationException("No native defaults fixture.");
}

using System;
using System.IO;
using System.Text.Json;

namespace SaveBindingEditor.Core;

public static class BindingErrors
{
    // Keep the original exception type, message and stack for callers and diagnostics.
    private static readonly object Guidance = new();

    internal static T Explain<T>(T error, string message) where T : Exception
    {
        error.Data[Guidance] ??= message;
        return error;
    }

    public static string ForPlayer(Exception error) => error.Data[Guidance] as string ?? error.Message;

    internal static bool IsInvalidRecord(Exception error) =>
        error is InvalidDataException or ArgumentException or JsonException or InvalidOperationException or FormatException;

    internal const string Unreadable = "The editor couldn’t read this Shuffle binding. Open the original campaign file that goes with your save.";
}

using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace StarsOfDestiny.Launcher.Reporting;

// Apply the same rules to log lines and every free-text field in Report.txt.
internal sealed class DiagnosticSanitizer
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static Regex Pattern(string expression) => new(expression,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(250));

    // Leave drive letters and file URIs for the path rule, including escaped backslashes.
    private static readonly Regex Url = Pattern(
        @"\b(?:(?!file:)[a-z][a-z0-9+.-]{1,30}:(?:[\\/]{2,}|%2f%2f)|https?%3a%2f%2f|www\.|mailto:)[^\s<>""']+" +
        @"|\b[\w.-]+\.[a-z]{2,}(?:/[^?\s]*)?[?#][^\s<>""']+");
    private static readonly Regex Authorization = Pattern(
        @"\b(?:authorization|proxy-authorization|(?:set-)?cookie|x-api-key|private[-_ ]?key)\b[""']?\s*[:=].*");
    private static readonly Regex Credentials = Pattern(
        @"\b(?:bearer|basic)\s+[\w.+/=_~-]+|\b(?:gh[pousr]_|github_pat_|glpat-|sk-|xox[baprs]-|AKIA|AIza)[\w-]{8,}" +
        @"|\beyJ[\w-]+\.[\w-]+\.[\w-]*");
    private const string PersonalField =
        @"(?:windows|local|steam|os|current|logged[-_ ]?in)?[-_ ]?user(?:[-_ ]?(?:name|id))?|" +
        @"(?:computer|machine|host|device|pc|login|account)(?:[-_ ]?(?:name|id))?|domain|" +
        @"steam[-_ ]?(?:id(?:3|32|64)?|account(?:[-_ ]?id)?|(?:display[-_ ]?)?name|user(?:name)?)|persona[-_ ]?name|" +
        @"(?:[\w.-]+[-_. ]?)?(?:token|password|passwd|passphrase|secret|(?:secret|api|access)[-_ ]?key|credentials?)|" +
        @"pwd|pass|auth|session(?:[-_ ]?id)?|signature|sig|uid|sid";
    private const string FieldValue =
        @"(?:""(?:\\.|[^""\\])*""|'[^']*'|.*?(?=\s+[\w.-]+\s*[:=]|[,;|]\s*[""']?[\w.-]+[""']?\s*[:=]|$))";
    private static readonly Regex IdentityOrSecret = Pattern(
        @"(\b(?:" + PersonalField + @"|key)\b[""']?\s*(?:[:=]\s*|\s+is\s+)|" +
        @"(?:^|\s)[-/]{1,2}(?:" + PersonalField + @")\s+|\bsteam[-_ ]?id(?:3|32|64)?\s+)" + FieldValue);
    private static readonly Regex Markup = Pattern(@"<(?:" + PersonalField + @"|authorization|cookie)\b[^>]*>[^<]*");
    private static readonly Regex SteamOrSid = Pattern(
        @"(?<!\d)7656\d{13}(?!\d)|\bSTEAM_\d+:[01]:\d+\b|\[?U:\d+:\d+(?::\d+)?\]?|\bS-1-\d+(?:-\d+){2,}\b");
    private static readonly Regex Email = Pattern(@"[^\s<>""',;=]+@[^\s<>""',;]+");
    // Consume paths with spaces, including UNC and JSON paths. Preserve .NET and Unity line numbers.
    private static readonly Regex PersonalPath = Pattern(
        @"(?<![\w/])(?:file:[\\/]+|[a-z]:[\\/]+|[\\/]{2,}|/(?:[\w.~+-]+/|home\b|Users\b)|" +
        @"(?:~|%[\w()]+%|\$HOME|Users|userdata)[\\/])" +
        @".*?(?=:\s*(?:line\s*)?\d+\b|\(\d+(?:,\d+)?\)(?![\\/])|[""<>|]|\s+[\w.-]+\s*=(?!=)|$)");
    private static readonly Regex WindowsAccount = Pattern(@"\b[\w.-]+\\+[\w.$-]+");
    private static readonly Regex Ip = Pattern(
        @"(?<![\w.])(?:(?:\d{1,3}\.){3}\d{1,3}|[a-f0-9]*:[a-f0-9:]*:[a-f0-9:.]*(?:%[\w.-]+)?)(?!\w)");
    private static readonly Regex VersionPrefix = Pattern(
        @"(?:\b(?:assembly|file|product|game|launcher|engine)?\s*(?:version|ver|build)|BepInEx|Unity|Stars of Destiny)\b[""']?\s*[:=]?\s*[""']?v?$" +
        @"|\bLoading \[[\w .-]+ $");
    private static readonly Regex SeedField = Pattern(
        @"(\b[\w.-]*seed(?:value|text|number)?\b[""']?\s*(?:[:=]\s*|\s+)|<\w*seed>)" + FieldValue);
    private static readonly Regex PrivateKey = Pattern(@"-----(?:BEGIN|END) [^-]*PRIVATE KEY-----");
    private readonly bool _excludeSeed;
    private readonly string? _seed;
    private readonly string _user;
    private readonly string _machine;

    internal DiagnosticSanitizer(bool excludeSeed, string? seed, string user, string machine)
    {
        _excludeSeed = excludeSeed;
        _seed = seed;
        _user = user;
        _machine = machine;
    }

    internal string Text(string value)
    {
        if (value.Length > 65536 || PrivateKey.IsMatch(value))
            throw new InvalidDataException("Unsupported diagnostic text.");
        foreach (char c in value)
            if (char.IsControl(c) && c != '\t') throw new InvalidDataException("Unexpected control character.");

        string text = Authorization.Replace(value, "[credential]");
        if (text.Contains('<')) text = Markup.Replace(text, "[redacted]");
        if (text.Contains('.') || text.Contains(':') || text.Contains('%')) text = Url.Replace(text, "[url]");
        // Liberation chest rewards end with a game item ID such as key=key.earring.
        text = IdentityOrSecret.Replace(text, match =>
            text.Contains("LIBERATION chest=", StringComparison.Ordinal) &&
            match.Value.StartsWith("key=key.", StringComparison.Ordinal) && match.Index + match.Length == text.Length &&
            match.Value.AsSpan(8).IndexOfAnyExceptInRange('a', 'z') < 0
                ? match.Value : match.Groups[1].Value + "[redacted]");
        if (_excludeSeed)
        {
            // A seed can itself contain separators such as "; x=". Remove a known one
            // before parsing fields in old or mixed-session logs.
            if (_seed?.Contains('=') == true) text = HideLiteral(text, _seed, "[seed]");
            text = SeedField.Replace(text, "$1[seed]");
        }
        text = Credentials.Replace(text, "[credential]");
        text = SteamOrSid.Replace(text, "[id]");
        if (text.Contains('@')) text = Email.Replace(text, "[email]");
        if (text.Contains('/') || text.Contains('\\'))
        {
            text = PersonalPath.Replace(text, "[path]");
            text = WindowsAccount.Replace(text, "[account]");
        }
        if (text.Contains('.') || text.Contains(':'))
        {
            string line = text;
            text = Ip.Replace(line, match =>
            {
                string address = match.Value.TrimEnd('.');
                if (!IPAddress.TryParse(address.Split('%')[0], out _)) return match.Value;
                if (!address.Contains(':') && VersionPrefix.IsMatch(line[..match.Index])) return match.Value;
                return "[ip]" + match.Value[address.Length..];
            });
        }
        text = HideLiteral(text, _user, "[user]");
        text = HideLiteral(text, _machine, "[machine]");
        if (_excludeSeed) text = HideLiteral(text, _seed, "[seed]");
        return text;
    }

    private static string HideLiteral(string text, string? value, string replacement)
    {
        if (string.IsNullOrWhiteSpace(value) || !text.Contains(value, StringComparison.OrdinalIgnoreCase)) return text;
        // Avoid matching short names inside method names and numeric seeds in dates,
        // version components or longer identifiers.
        if (long.TryParse(value, out _))
            return Regex.Replace(text, @"(?<![\w.])(?<!\d[-:/])" + Regex.Escape(value) + @"(?!\w|[.:/-]\d)",
                replacement, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));
        if (value.Length < 4)
            return Regex.Replace(text, @"(?<![\w.])" + Regex.Escape(value) + @"(?![\w.])", replacement,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));
        return text.Replace(value, replacement, StringComparison.OrdinalIgnoreCase);
    }

    internal byte[] Log(string source, int remaining)
    {
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        long length = input.Length;
        if (length > Math.Min(remaining, 32 * 1024 * 1024))
            throw new InvalidDataException("Log exceeds the export limit.");
        byte[] bytes = new byte[length];
        input.ReadExactly(bytes);
        ReadOnlySpan<byte> raw = bytes;
        if (raw.StartsWith("\uFEFF"u8)) raw = raw[3..];
        if (raw.StartsWith("MDMP"u8) || raw.StartsWith("MZ"u8))
            throw new InvalidDataException("Binary file.");

        // Decode one complete line at a time. Only return bytes after a successful
        // pass, even when a binary byte or a malformed sequence occurs at the end.
        using var clean = new MemoryStream(bytes.Length);
        using var writer = new StreamWriter(clean, StrictUtf8, leaveOpen: true);
        while (!raw.IsEmpty)
        {
            int end = raw.IndexOfAny((byte)'\r', (byte)'\n');
            if (end < 0) end = raw.Length;
            if (end > 4 * 65536) throw new InvalidDataException("Line exceeds the export limit.");
            writer.Write(Text(StrictUtf8.GetString(raw[..end])));
            raw = raw[end..];
            if (raw.StartsWith("\r"u8)) { writer.Write('\r'); raw = raw[1..]; }
            if (raw.StartsWith("\n"u8)) { writer.Write('\n'); raw = raw[1..]; }
            if (clean.Length > remaining) throw new InvalidDataException("Export limit exceeded.");
        }
        writer.Flush();
        if (clean.Length > remaining) throw new InvalidDataException("Export limit exceeded.");
        return clean.ToArray();
    }
}

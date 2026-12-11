using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace NetWasm.UI.Contrib;

/// <summary>An error, warning or <c>@debug</c> line from Sass, at a file, line and column when Sass gave one.</summary>
internal sealed class SassMessage
{
    public SassMessage(SassMessageKind kind, string message, string? file, int line, int column)
    {
        Kind = kind;
        Message = message;
        File = file;
        Line = line;
        Column = column;
    }

    public SassMessageKind Kind { get; }
    public string Message { get; }

    /// <summary>The full path, or null when Sass gave no location.</summary>
    public string? File { get; }

    public int Line { get; }
    public int Column { get; }

    public override string ToString() => $"{File}({Line},{Column}): {Kind}: {Message}";
}

internal enum SassMessageKind
{
    Error,
    Warning,
    Debug,
}

/// <summary>
/// Reads what the Sass command line writes to stderr (run with <c>--no-color --no-unicode</c>): each message starts
/// with <c>Error: </c>, <c>WARNING: </c> or <c>DEPRECATION WARNING [id]: </c> (<c>Deprecation Warning</c> before 1.9x), then come more lines of the message,
/// a source snippet, and a stack trace whose first frame (<c>  path line:column  member</c>) is where it happened.
/// <c>@debug</c> is one line: <c>path:line DEBUG: message</c>.
/// </summary>
internal static class SassOutput
{
    private static readonly Regex Start = new(
        @"^(?:(?<error>Error)|(?<warning>WARNING|(?i:Deprecation Warning)(?: \[[^\]]*\])?)|(?<debug>.+?):(?<debugLine>\d+) DEBUG)(?::(?<text> .*)?)?$",
        RegexOptions.CultureInvariant);

    // A frame: "  a.scss 2:10  root stylesheet" (a path, then line:column, then two spaces and the member, or the end).
    private static readonly Regex Frame = new(
        @"^\s+(?<path>\S.*?) (?<line>\d+):(?<column>\d+)(?:\s{2,}.*)?$",
        RegexOptions.CultureInvariant);

    // A snippet line: "2 | color: $x;", "  | ^^", or its "  ," and "  '" borders.
    private static readonly Regex Snippet = new(@"^\s*\d*\s*[|│]", RegexOptions.CultureInvariant);

    private static readonly Regex Border = new(@"^\s*[,'╷╵]\s*$", RegexOptions.CultureInvariant);

    /// <param name="stderr">Sass's standard error.</param>
    /// <param name="workingDirectory">The folder Sass ran in: its paths are relative to it.</param>
    public static List<SassMessage> Parse(string stderr, string workingDirectory)
    {
        var messages = new List<SassMessage>();
        var lines = stderr.Replace("\r\n", "\n").Split('\n');
        var i = 0;
        while (i < lines.Length)
        {
            var start = Start.Match(lines[i]);
            if (!start.Success)
            {
                i++;
                continue;
            }

            if (start.Groups["debug"].Success)
            {
                messages.Add(new SassMessage(
                    SassMessageKind.Debug,
                    start.Groups["text"].Value.Trim(),
                    FullPath(start.Groups["debug"].Value, workingDirectory),
                    int.Parse(start.Groups["debugLine"].Value, System.Globalization.CultureInfo.InvariantCulture),
                    1));
                i++;
                continue;
            }

            var kind = start.Groups["error"].Success ? SassMessageKind.Error : SassMessageKind.Warning;
            var text = new StringBuilder(start.Groups["text"].Value.Trim());
            if (start.Groups["warning"].Value.StartsWith("Deprecation", System.StringComparison.OrdinalIgnoreCase))
            {
                text.Insert(0, "Deprecation: ");
            }

            // The message goes on until a blank line, the snippet, or a frame; a frame is where it happened.
            var inMessage = true;
            string? file = null;
            int line = 0, column = 0;
            i++;
            for (; i < lines.Length && !Start.IsMatch(lines[i]); i++)
            {
                var current = lines[i];
                if (current.Trim().Length == 0)
                {
                    inMessage = false;
                    continue;
                }

                if (Snippet.IsMatch(current) || Border.IsMatch(current))
                {
                    inMessage = false;
                    continue;
                }

                var frame = Frame.Match(current);
                if (frame.Success)
                {
                    inMessage = false;
                    if (file == null)
                    {
                        file = FullPath(frame.Groups["path"].Value, workingDirectory);
                        line = int.Parse(frame.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture);
                        column = int.Parse(frame.Groups["column"].Value, System.Globalization.CultureInfo.InvariantCulture);
                    }

                    continue;
                }

                if (inMessage)
                {
                    text.Append(' ').Append(current.Trim());
                }
            }

            messages.Add(new SassMessage(kind, text.ToString(), file, line, column));
        }

        return messages;
    }

    /// <summary>A path as Sass prints it (relative to its folder, absolute, or a <c>file:</c> URL), made full.</summary>
    internal static string FullPath(string path, string workingDirectory)
    {
        if (path.StartsWith("file:", System.StringComparison.OrdinalIgnoreCase) && System.Uri.TryCreate(path, System.UriKind.Absolute, out var uri))
        {
            return Path.GetFullPath(uri.LocalPath);
        }

        try
        {
            return Path.GetFullPath(Path.Combine(workingDirectory, path));
        }
        catch (System.Exception)
        {
            return path;
        }
    }
}

using System.Text;

namespace NetWasm.UI.Contrib;

/// <summary>
/// Quoting for <c>ProcessStartInfo.Arguments</c>, which .NET splits by the Windows rules on every OS
/// (netstandard2.0 has no <c>ArgumentList</c>).
/// </summary>
internal static class CommandLine
{
    public static string Quote(string argument)
    {
        if (argument.Length > 0 && argument.IndexOfAny(new[] { ' ', '\t', '\n', '"' }) < 0)
        {
            return argument;
        }

        var b = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var c in argument)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }

            // Backslashes before a quote are doubled, and the quote escaped.
            b.Append('\\', c == '"' ? (backslashes * 2) + 1 : backslashes);
            backslashes = 0;
            b.Append(c);
        }

        // Backslashes before the closing quote are doubled.
        b.Append('\\', backslashes * 2).Append('"');
        return b.ToString();
    }

    public static string Join(System.Collections.Generic.IEnumerable<string> arguments)
    {
        var b = new StringBuilder();
        foreach (var a in arguments)
        {
            if (b.Length > 0)
            {
                b.Append(' ');
            }

            b.Append(Quote(a));
        }

        return b.ToString();
    }
}

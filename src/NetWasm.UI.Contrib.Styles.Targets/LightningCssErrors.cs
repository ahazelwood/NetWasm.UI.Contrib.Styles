using System;
using System.IO;
using System.Text.RegularExpressions;

namespace NetWasm.UI.Contrib;

/// <summary>An error from the Lightning CSS step, at a file and (when known) a line and column.</summary>
internal sealed class TargetsDiagnostic
{
    public TargetsDiagnostic(string code, string message, string file, int line = 0, int column = 0)
    {
        Code = code;
        Message = message;
        File = file;
        Line = line;
        Column = column;
    }

    public string Code { get; }
    public string Message { get; }
    public string File { get; }
    public int Line { get; }
    public int Column { get; }

    public override string ToString() => $"{File}({Line},{Column}): error {Code}: {Message}";
}

/// <summary>
/// Turns what the Lightning CSS command line prints on failure into a diagnostic. It panics with the Debug form of the
/// error, <c>called `Result::unwrap()` on an `Err` value: …</c>:
/// <list type="bullet">
/// <item><c>Error { kind: UnexpectedToken(Ident("foo")), loc: Some(ErrorLocation { filename: "…", line: 1, column: 17 }) }</c>,
/// an error in the stylesheet (the line counted from 0): NWCS101 on the side stylesheet it came from, found from the
/// <c>/* Card.nwui.css */</c> line the bundler writes before each one;</item>
/// <item><c>BrowserNotFound("nonsense")</c>, <c>UnknownBrowserVersion("chrome", "9999")</c>, <c>Nom(" or")</c>, …, a
/// browserslist error: NWCS102 on the project;</item>
/// <item>anything else: NWCS105.</item>
/// </list>
/// </summary>
internal static class LightningCssErrors
{
    private static readonly Regex ErrValue = new(@"on an `Err` value: (?<value>.*)$", RegexOptions.CultureInvariant | RegexOptions.Multiline);

    private static readonly Regex StyleError = new(
        @"^Error \{ kind: (?<kind>.*?), loc: Some\(ErrorLocation \{ filename: ""(?<file>(?:[^""\\]|\\.)*)"", line: (?<line>\d+), column: (?<column>\d+) \}\) \}",
        RegexOptions.CultureInvariant);

    // A variant of browserslist-rs's Error: BrowserNotFound("x"), UnknownBrowserVersion("chrome", "9999"), Nom("…").
    // Not std::io::Error's Debug forms (Os { … }, Custom { … }, Kind(…)).
    private static readonly Regex QueryError = new(@"^(?!Os |Custom |Kind\()[A-Z][A-Za-z]*(\(.*\))?$", RegexOptions.CultureInvariant);

    private static readonly Regex Header = new(@"^/\* (?<label>.+) \*/$", RegexOptions.CultureInvariant);

    public static TargetsDiagnostic Map(string output, string bundleFile, string bundleText, string projectDirectory, string projectFile, string browsers)
    {
        var text = output.Trim();
        if (text.Length == 0)
        {
            return new TargetsDiagnostic("NWCS105", "Lightning CSS failed without a message.", projectFile);
        }

        var err = ErrValue.Match(text);
        var value = err.Success ? err.Groups["value"].Value.Trim() : string.Empty;
        var style = StyleError.Match(value);
        if (style.Success)
        {
            return Stylesheet(style, bundleFile, bundleText, projectDirectory);
        }

        if (value.Length > 0 && browsers.Trim().Length > 0 && QueryError.IsMatch(value))
        {
            return new TargetsDiagnostic(
                "NWCS102",
                $"NetWasmUIContribStylesBrowsers is not a browsers query Lightning CSS can read ('{browsers}'): {value}",
                projectFile);
        }

        return new TargetsDiagnostic("NWCS105", "Lightning CSS failed: " + (value.Length > 0 ? value : OneLine(text)), projectFile);
    }

    private static TargetsDiagnostic Stylesheet(Match style, string bundleFile, string bundleText, string projectDirectory)
    {
        var kind = style.Groups["kind"].Value;
        var line = int.Parse(style.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture);
        var column = int.Parse(style.Groups["column"].Value, System.Globalization.CultureInfo.InvariantCulture);
        var lines = bundleText.Replace("\r\n", "\n").Split('\n');
        var index = Math.Min(Math.Max(line, 0), lines.Length - 1);
        string? label = null;
        for (var i = index; i >= 0; i--)
        {
            var header = Header.Match(lines[i]);
            if (header.Success)
            {
                label = header.Groups["label"].Value;
                break;
            }
        }

        var snippet = lines[index].Trim();
        if (snippet.Length > 120)
        {
            snippet = snippet.Substring(0, 117) + "...";
        }

        var where = $"{bundleFile}:{index + 1}:{column}";
        if (label == null)
        {
            return new TargetsDiagnostic("NWCS101", $"Lightning CSS: {kind} (at {snippet})", bundleFile, index + 1, column);
        }

        // A <style> block's rules are labelled "Card.nwui <style scoped>": the file is the template.
        var block = label.IndexOf(" <style", System.StringComparison.Ordinal);
        if (block > 0)
        {
            label = label.Substring(0, block);
        }

        var side = Path.GetFullPath(Path.Combine(projectDirectory, label.Replace("* /", "*/")));
        return new TargetsDiagnostic(
            "NWCS101",
            $"Lightning CSS: {kind}. In this file's rules as bundled, {where}: {snippet}",
            side);
    }

    private static string OneLine(string text) => Regex.Replace(text, @"\s*\r?\n\s*", " ").Trim();
}

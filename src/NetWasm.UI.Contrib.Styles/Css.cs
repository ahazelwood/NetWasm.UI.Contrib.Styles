using System.Collections.Generic;
using System.Text;

namespace NetWasm.UI.Contrib.Styles;

/// <summary>Where a piece of CSS came from: for error messages with a file, line and column.</summary>
internal sealed class StyleSource
{
    public StyleSource(string path, string fileText, int baseOffset)
    {
        Path = path;
        FileText = fileText;
        BaseOffset = baseOffset;
    }

    /// <summary>The file the text is in (a side stylesheet or a partial).</summary>
    public string Path { get; }

    /// <summary>The whole file, for computing lines.</summary>
    public string FileText { get; }

    /// <summary>Where the parsed text starts in <see cref="FileText"/> (a <c>&lt;style&gt;</c> block's content).</summary>
    public int BaseOffset { get; }

    /// <summary>1-based line and column of <paramref name="offset"/> (relative to the parsed text).</summary>
    public (int Line, int Column) Position(int offset)
    {
        var at = System.Math.Max(0, System.Math.Min(FileText.Length, BaseOffset + offset));
        var line = 1;
        var column = 1;
        for (var i = 0; i < at; i++)
        {
            if (FileText[i] == '\n')
            {
                line++;
                column = 1;
            }
            else
            {
                column++;
            }
        }

        return (line, column);
    }
}

/// <summary>An error in a stylesheet, reported as a build error at its file and line.</summary>
internal sealed class StyleException : System.Exception
{
    public StyleException(string code, string message, StyleSource source, int offset)
        : base(message)
    {
        Code = code;
        Origin = source;
        Offset = offset;
    }

    public string Code { get; }
    public StyleSource Origin { get; }
    public int Offset { get; }
}

internal abstract class CssNode
{
    protected CssNode(StyleSource source, int offset)
    {
        Origin = source;
        Offset = offset;
    }

    public StyleSource Origin { get; }
    public int Offset { get; }
}

/// <summary>A declaration (<c>color: red</c>) or, in SCSS, a variable assignment or other statement, without its ';'.</summary>
internal sealed class CssDeclaration : CssNode
{
    public CssDeclaration(string text, StyleSource source, int offset)
        : base(source, offset) => Text = text;

    public string Text { get; set; }
}

/// <summary>A style rule: a selector list and a block that may hold declarations and nested rules.</summary>
internal sealed class CssRule : CssNode
{
    public CssRule(string selector, StyleSource source, int offset)
        : base(source, offset) => Selector = selector;

    public string Selector { get; set; }
    public List<CssNode> Body { get; set; } = new();
}

/// <summary>An at-rule: <c>@media (…) { … }</c>, or a statement such as <c>@layer a, b;</c> (no body).</summary>
internal sealed class CssAtRule : CssNode
{
    public CssAtRule(string name, string prelude, List<CssNode>? body, StyleSource source, int offset)
        : base(source, offset)
    {
        Name = name;
        Prelude = prelude;
        Body = body;
    }

    /// <summary>Lower case, without '@'.</summary>
    public string Name { get; }
    public string Prelude { get; set; }
    public List<CssNode>? Body { get; set; }
}

/// <summary>
/// Reads CSS (or SCSS) into a tree of rules, at-rules and declarations. It doesn't validate property values: it only
/// needs to know where rules, blocks and statements start and end, skipping strings, comments and brackets. In a
/// block, text up to ';' is a declaration and text up to '{' starts a nested rule, which is how CSS nesting reads
/// in practice. SCSS adds '//' comments and '#{…}' interpolation.
/// </summary>
internal sealed class CssParser
{
    private readonly string s;
    private readonly StyleSource source;
    private readonly bool scss;
    private int pos;

    private CssParser(string text, StyleSource source, bool scss)
    {
        s = text;
        this.source = source;
        this.scss = scss;
    }

    public static List<CssNode> Parse(string text, StyleSource source, bool scss)
    {
        var parser = new CssParser(text, source, scss);
        var nodes = parser.ParseBlock(topLevel: true);
        return nodes;
    }

    private List<CssNode> ParseBlock(bool topLevel)
    {
        var nodes = new List<CssNode>();
        while (true)
        {
            SkipTrivia();
            if (pos >= s.Length)
            {
                if (!topLevel)
                {
                    throw Error("Missing '}' to close the block.", s.Length);
                }

                return nodes;
            }

            if (s[pos] == '}')
            {
                if (topLevel)
                {
                    throw Error("Unexpected '}'.", pos);
                }

                pos++;
                return nodes;
            }

            if (s[pos] == ';')
            {
                pos++;
                continue;
            }

            var start = pos;
            var (prelude, end) = ReadPrelude();
            if (end == '{')
            {
                pos++;
                if (prelude.StartsWith("--", System.StringComparison.Ordinal) && prelude.IndexOf(':') > 0)
                {
                    // A custom property whose value is a {} block: kept as written.
                    var close = SkipToBlockEnd(pos);
                    nodes.Add(new CssDeclaration(prelude + "{" + s.Substring(pos, close - pos) + "}", source, start));
                    pos = close + 1;
                    continue;
                }

                if (prelude.Length > 0 && prelude[0] == '@')
                {
                    var (name, rest) = SplitAtRule(prelude);
                    nodes.Add(new CssAtRule(name, rest, ParseBlock(topLevel: false), source, start));
                }
                else
                {
                    if (prelude.Length == 0)
                    {
                        throw Error("A block needs a selector before '{'.", start);
                    }

                    nodes.Add(new CssRule(prelude, source, start) { Body = ParseBlock(topLevel: false) });
                }

                continue;
            }

            // ';', '}' or the end: a statement.
            if (end == ';')
            {
                pos++;
            }

            if (prelude.Length == 0)
            {
                continue;
            }

            if (prelude[0] == '@')
            {
                var (name, rest) = SplitAtRule(prelude);
                nodes.Add(new CssAtRule(name, rest, null, source, start));
            }
            else
            {
                nodes.Add(new CssDeclaration(prelude, source, start));
            }
        }
    }

    private static (string Name, string Prelude) SplitAtRule(string prelude)
    {
        var i = 1;
        while (i < prelude.Length && (char.IsLetterOrDigit(prelude[i]) || prelude[i] is '-' or '_'))
        {
            i++;
        }

        return (prelude.Substring(1, i - 1).ToLowerInvariant(), prelude.Substring(i).Trim());
    }

    /// <summary>
    /// Reads up to (not including) a '{', ';' or '}' outside strings and brackets. Comments become a space and runs
    /// of whitespace one space. Returns the text, trimmed, and the character that ended it ('\0' at the end).
    /// </summary>
    private (string Text, char End) ReadPrelude()
    {
        var b = new StringBuilder();
        var depth = 0;
        while (pos < s.Length)
        {
            var c = s[pos];
            if (c is '"' or '\'')
            {
                var end = SkipString(pos);
                b.Append(s, pos, end - pos);
                pos = end;
                continue;
            }

            if (c == '/' && pos + 1 < s.Length && s[pos + 1] == '*')
            {
                SkipComment();
                AppendSpace(b);
                continue;
            }

            if (scss && c == '/' && pos + 1 < s.Length && s[pos + 1] == '/' && depth == 0)
            {
                SkipLineComment();
                AppendSpace(b);
                continue;
            }

            if (scss && c == '#' && pos + 1 < s.Length && s[pos + 1] == '{')
            {
                var close = SkipToBlockEnd(pos + 2);
                b.Append(s, pos, close + 1 - pos);
                pos = close + 1;
                continue;
            }

            if (c is '(' or '[')
            {
                depth++;
            }
            else if (c is ')' or ']')
            {
                depth = System.Math.Max(0, depth - 1);
            }
            else if (depth == 0 && c is '{' or ';' or '}')
            {
                return (b.ToString().Trim(), c);
            }

            if (char.IsWhiteSpace(c))
            {
                AppendSpace(b);
                pos++;
                continue;
            }

            if (c == '\\' && pos + 1 < s.Length)
            {
                b.Append(c).Append(s[pos + 1]);
                pos += 2;
                continue;
            }

            b.Append(c);
            pos++;
        }

        return (b.ToString().Trim(), '\0');
    }

    private static void AppendSpace(StringBuilder b)
    {
        if (b.Length > 0 && b[b.Length - 1] != ' ')
        {
            b.Append(' ');
        }
    }

    private void SkipTrivia()
    {
        while (pos < s.Length)
        {
            if (char.IsWhiteSpace(s[pos]))
            {
                pos++;
            }
            else if (s[pos] == '/' && pos + 1 < s.Length && s[pos + 1] == '*')
            {
                SkipComment();
            }
            else if (scss && s[pos] == '/' && pos + 1 < s.Length && s[pos + 1] == '/')
            {
                SkipLineComment();
            }
            else if (StartsWith("<!--") || StartsWith("-->"))
            {
                // CDO/CDC tokens, allowed and ignored at the top level of a stylesheet.
                pos += s[pos] == '<' ? 4 : 3;
            }
            else
            {
                return;
            }
        }
    }

    private bool StartsWith(string value) => string.CompareOrdinal(s, pos, value, 0, value.Length) == 0;

    private void SkipComment()
    {
        var end = s.IndexOf("*/", pos + 2, System.StringComparison.Ordinal);
        if (end < 0)
        {
            throw Error("Unterminated comment: add '*/'.", pos);
        }

        pos = end + 2;
    }

    private void SkipLineComment()
    {
        while (pos < s.Length && s[pos] != '\n')
        {
            pos++;
        }
    }

    /// <summary>The index just past the string literal starting at <paramref name="i"/>.</summary>
    private int SkipString(int i)
    {
        var quote = s[i];
        i++;
        while (i < s.Length && s[i] != quote)
        {
            if (s[i] == '\\')
            {
                i++;
            }
            else if (s[i] == '\n')
            {
                throw Error("Unterminated string.", i);
            }

            i++;
        }

        if (i >= s.Length)
        {
            throw Error("Unterminated string.", i);
        }

        return i + 1;
    }

    /// <summary>The index of the '}' that closes a block whose content starts at <paramref name="i"/>.</summary>
    private int SkipToBlockEnd(int i)
    {
        var depth = 1;
        while (i < s.Length)
        {
            var c = s[i];
            if (c is '"' or '\'')
            {
                i = SkipString(i);
                continue;
            }

            if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
            {
                var end = s.IndexOf("*/", i + 2, System.StringComparison.Ordinal);
                i = end < 0 ? s.Length : end + 2;
                continue;
            }

            if (c == '{')
            {
                depth++;
            }
            else if (c == '}' && --depth == 0)
            {
                return i;
            }

            i++;
        }

        throw Error("Missing '}'.", i);
    }

    private StyleException Error(string message, int offset) => new("NWCS001", message, source, offset);
}

/// <summary>Writes a tree back as compact CSS: one top-level rule per line, no comments.</summary>
internal static class CssWriter
{
    public static void Write(List<CssNode> nodes, StringBuilder b, bool topLevel = true)
    {
        foreach (var node in nodes)
        {
            switch (node)
            {
                case CssDeclaration d:
                    b.Append(d.Text).Append(';');
                    break;
                case CssRule r:
                    b.Append(r.Selector).Append('{');
                    Write(r.Body, b, topLevel: false);
                    b.Append('}');
                    break;
                case CssAtRule a:
                    b.Append('@').Append(a.Name);
                    if (a.Prelude.Length > 0)
                    {
                        b.Append(' ').Append(a.Prelude);
                    }

                    if (a.Body is null)
                    {
                        b.Append(';');
                    }
                    else
                    {
                        b.Append('{');
                        Write(a.Body, b, topLevel: false);
                        b.Append('}');
                    }

                    break;
            }

            if (topLevel)
            {
                b.Append('\n');
            }
        }
    }
}

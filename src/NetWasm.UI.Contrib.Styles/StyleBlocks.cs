using System.Collections.Generic;

namespace NetWasm.UI.Contrib;

/// <summary>What a <c>&lt;style&gt;</c> block in a <c>.nwui</c> file does with its rules.</summary>
internal enum StyleBlockKind
{
    /// <summary><c>&lt;style&gt;</c>: page-wide, written as it is.</summary>
    Global,

    /// <summary><c>&lt;style scoped&gt;</c>: matches the component's own elements, through its scope attribute.</summary>
    Scoped,

    /// <summary><c>&lt;style module&gt;</c>: classes renamed, with C# constants, like a side stylesheet.</summary>
    Module,
}

/// <summary>A top-level <c>&lt;style&gt;</c> block of a template.</summary>
internal sealed class StyleBlock
{
    public StyleBlock(StyleBlockKind kind, bool isScss, int tagOffset, int contentOffset, string content)
    {
        Kind = kind;
        IsScss = isScss;
        TagOffset = tagOffset;
        ContentOffset = contentOffset;
        Content = content;
    }

    public StyleBlockKind Kind { get; }

    /// <summary><c>lang="scss"</c>.</summary>
    public bool IsScss { get; }

    /// <summary>Where <c>&lt;style</c> starts in the template (for errors about the tag).</summary>
    public int TagOffset { get; }

    /// <summary>Where the content starts in the template (for errors in the CSS).</summary>
    public int ContentOffset { get; }

    public string Content { get; }
}

/// <summary>
/// Finds the top-level <c>&lt;style&gt;</c> blocks of a <c>.nwui</c> template: the ones beside its root element, which
/// NetWasm.UI's template compiler leaves to this package once the package lists <c>style</c> in
/// <c>NetWasmUITemplateBlocks</c>. A <c>&lt;style&gt;</c> inside the markup is an ordinary element and is left alone.
/// </summary>
/// <remarks>
/// It reads only as much of the template as it needs to know the element depth: tags and their quoted attribute
/// values, comments (<c>@* *@</c>, <c>&lt;!-- --&gt;</c>), and C# in <c>@code { }</c>, <c>@{ }</c>, <c>@( )</c> and
/// the parentheses of <c>@if</c>, <c>@foreach</c> and the other blocks, so a <c>&lt;</c> in C# isn't read as a tag.
/// </remarks>
internal static class StyleBlocks
{
    // Elements without an end tag (HTML's void elements).
    private static readonly HashSet<string> Void = new(System.StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr",
    };

    /// <summary>The template's top-level <c>&lt;style&gt;</c> blocks, in order.</summary>
    /// <exception cref="StyleException">A block with an attribute or <c>lang</c> this package doesn't know, or no end tag.</exception>
    public static List<StyleBlock> Find(string text, StyleSource tagSource)
    {
        var blocks = new List<StyleBlock>();
        var depth = 0;
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '@')
            {
                i = SkipRazor(text, i);
                continue;
            }

            if (c != '<')
            {
                i++;
                continue;
            }

            if (Starts(text, i, "<!--"))
            {
                i = Find(text, i + 4, "-->", 3);
                continue;
            }

            if (i + 1 < text.Length && text[i + 1] == '/')
            {
                var close = text.IndexOf('>', i);
                i = close < 0 ? text.Length : close + 1;
                depth = System.Math.Max(0, depth - 1);
                continue;
            }

            if (i + 1 >= text.Length || !char.IsLetter(text[i + 1]))
            {
                i++;
                continue;
            }

            var nameEnd = i + 1;
            while (nameEnd < text.Length && (char.IsLetterOrDigit(text[nameEnd]) || text[nameEnd] == '-' || text[nameEnd] == '.' || text[nameEnd] == ':'))
            {
                nameEnd++;
            }

            var name = text.Substring(i + 1, nameEnd - i - 1);
            var (tagEnd, selfClosing, attributes) = ReadTag(text, nameEnd);
            if (depth == 0 && string.Equals(name, "style", System.StringComparison.OrdinalIgnoreCase))
            {
                var end = IndexOfIgnoreCase(text, "</style", tagEnd);
                if (end < 0)
                {
                    throw new StyleException("NWCS001", "This <style> block has no </style>.", tagSource, i);
                }

                blocks.Add(Block(attributes, i, tagEnd, text.Substring(tagEnd, end - tagEnd), tagSource));
                var close = text.IndexOf('>', end);
                i = close < 0 ? text.Length : close + 1;
                continue;
            }

            i = tagEnd;
            if (selfClosing || Void.Contains(name))
            {
                continue;
            }

            // Raw-text elements: their content isn't markup.
            if (string.Equals(name, "script", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "style", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "textarea", System.StringComparison.OrdinalIgnoreCase))
            {
                var end = IndexOfIgnoreCase(text, "</" + name, i);
                if (end < 0)
                {
                    return blocks;
                }

                var close = text.IndexOf('>', end);
                i = close < 0 ? text.Length : close + 1;
                continue;
            }

            depth++;
        }

        return blocks;
    }

    private static StyleBlock Block(List<(string Name, string? Value, int Offset)> attributes, int tagOffset, int contentOffset, string content, StyleSource source)
    {
        var kind = StyleBlockKind.Global;
        var isScss = false;
        foreach (var (name, value, offset) in attributes)
        {
            switch (name.ToLowerInvariant())
            {
                case "scoped" when value is null:
                case "module" when value is null:
                    var next = name.Equals("scoped", System.StringComparison.OrdinalIgnoreCase) ? StyleBlockKind.Scoped : StyleBlockKind.Module;
                    if (kind != StyleBlockKind.Global && kind != next)
                    {
                        throw new StyleException("NWCS012", "A <style> block is either scoped or module, not both.", source, offset);
                    }

                    kind = next;
                    break;
                case "lang" when value is not null && (value.Equals("css", System.StringComparison.OrdinalIgnoreCase) || value.Equals("scss", System.StringComparison.OrdinalIgnoreCase)):
                    isScss = value.Equals("scss", System.StringComparison.OrdinalIgnoreCase);
                    break;
                case "lang":
                    throw new StyleException("NWCS012", $"lang=\"{value}\" isn't supported in a <style> block. Write lang=\"scss\", or leave lang out for CSS.", source, offset);
                default:
                    throw new StyleException(
                        "NWCS012",
                        $"'{name}' isn't an attribute of a component's <style> block. Use scoped, module or lang=\"scss\" (a plain <style> is page-wide).",
                        source,
                        offset);
            }
        }

        return new StyleBlock(kind, isScss, tagOffset, contentOffset, content);
    }

    // The attributes of a start tag, from just after its name to just after its '>'.
    private static (int End, bool SelfClosing, List<(string Name, string? Value, int Offset)> Attributes) ReadTag(string text, int i)
    {
        var attributes = new List<(string, string?, int)>();
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '>')
            {
                return (i + 1, false, attributes);
            }

            if (c == '/' && i + 1 < text.Length && text[i + 1] == '>')
            {
                return (i + 2, true, attributes);
            }

            if (char.IsWhiteSpace(c) || c == '/')
            {
                i++;
                continue;
            }

            var start = i;
            if (c == '@' && i + 1 < text.Length && text[i + 1] == '(')
            {
                i = SkipBalanced(text, i + 1, '(', ')');
            }

            while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] != '=' && text[i] != '>' && !(text[i] == '/' && i + 1 < text.Length && text[i + 1] == '>'))
            {
                i++;
            }

            var name = text.Substring(start, i - start);
            string? value = null;
            var j = i;
            while (j < text.Length && char.IsWhiteSpace(text[j]))
            {
                j++;
            }

            if (j < text.Length && text[j] == '=')
            {
                j++;
                while (j < text.Length && char.IsWhiteSpace(text[j]))
                {
                    j++;
                }

                if (j < text.Length && (text[j] == '"' || text[j] == '\''))
                {
                    var quote = text[j];
                    var close = text.IndexOf(quote, j + 1);
                    close = close < 0 ? text.Length : close;
                    value = text.Substring(j + 1, close - j - 1);
                    i = System.Math.Min(text.Length, close + 1);
                }
                else
                {
                    var k = j;
                    while (k < text.Length && !char.IsWhiteSpace(text[k]) && text[k] != '>')
                    {
                        k++;
                    }

                    value = text.Substring(j, k - j);
                    i = k;
                }
            }

            if (name.Length > 0)
            {
                attributes.Add((name, value, start));
            }
        }

        return (text.Length, false, attributes);
    }

    // At '@': skips a Razor comment, a code block or an expression's C#, so '<' in C# isn't a tag.
    private static int SkipRazor(string text, int i)
    {
        if (Starts(text, i, "@*"))
        {
            return Find(text, i + 2, "*@", 2);
        }

        if (Starts(text, i, "@@"))
        {
            return i + 2;
        }

        var j = i + 1;
        if (j < text.Length && text[j] == '{')
        {
            return SkipBalanced(text, j, '{', '}');
        }

        if (j < text.Length && text[j] == '(')
        {
            return SkipBalanced(text, j, '(', ')');
        }

        var start = j;
        while (j < text.Length && (char.IsLetterOrDigit(text[j]) || text[j] == '_'))
        {
            j++;
        }

        var word = text.Substring(start, j - start);
        var k = j;
        while (k < text.Length && char.IsWhiteSpace(text[k]))
        {
            k++;
        }

        // @code { … } and @functions { … }: C# to the matching brace.
        if ((word == "code" || word == "functions") && k < text.Length && text[k] == '{')
        {
            return SkipBalanced(text, k, '{', '}');
        }

        // @if (…), @foreach (…), @while (…), @switch (…), @using (…) and the rest: their condition is C#.
        if (word.Length > 0 && k < text.Length && text[k] == '(')
        {
            return SkipBalanced(text, k, '(', ')');
        }

        return j;
    }

    // From an opening bracket to just after its match, skipping C# strings, characters and comments.
    private static int SkipBalanced(string text, int i, char open, char close)
    {
        var depth = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '"' || c == '\'')
            {
                var verbatim = c == '"' && i > 0 && text[i - 1] == '@';
                i++;
                while (i < text.Length && text[i] != c)
                {
                    if (text[i] == '\\' && !verbatim)
                    {
                        i++;
                    }
                    else if (verbatim && text[i] == '"' && i + 1 < text.Length && text[i + 1] == '"')
                    {
                        i++;
                    }

                    i++;
                }

                i++;
                continue;
            }

            if (Starts(text, i, "//"))
            {
                var end = text.IndexOf('\n', i);
                i = end < 0 ? text.Length : end + 1;
                continue;
            }

            if (Starts(text, i, "/*"))
            {
                i = Find(text, i + 2, "*/", 2);
                continue;
            }

            if (c == open)
            {
                depth++;
            }
            else if (c == close)
            {
                depth--;
                if (depth == 0)
                {
                    return i + 1;
                }
            }

            i++;
        }

        return text.Length;
    }

    private static bool Starts(string text, int i, string s) => string.CompareOrdinal(text, i, s, 0, s.Length) == 0;

    private static int Find(string text, int from, string s, int length)
    {
        var at = text.IndexOf(s, from, System.StringComparison.Ordinal);
        return at < 0 ? text.Length : at + length;
    }

    private static int IndexOfIgnoreCase(string text, string s, int from) =>
        text.IndexOf(s, from, System.StringComparison.OrdinalIgnoreCase);
}

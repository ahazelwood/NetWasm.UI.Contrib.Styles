using System.Collections.Generic;
using System.Text;

namespace NetWasm.UI.Contrib;

/// <summary>
/// Scopes a component's CSS by renaming its classes: <c>.title</c> becomes <c>.title-k3x9a0qe</c>, a name no other
/// component uses, and the component's elements use the new name through a generated constant
/// (<c>class="@CardCss.Title"</c>). This needs nothing from NetWasm.UI's template compiler.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><c>:global(x)</c> keeps <c>x</c> as written (no renaming).</item>
/// <item>Every top-level selector must name at least one of the component's classes, so a rule can't style the whole
/// page by accident (<c>h2 { }</c> is an error; <c>.card h2 { }</c> and <c>:global(h2) { }</c> are fine). Nested rules
/// are relative to their parent and are not checked.</item>
/// <item>Ids, element names, keyframe names and custom properties are not renamed.</item>
/// </list>
/// </remarks>
internal static class CssClassNames
{
    // At-rules whose blocks hold style rules (renamed like the top level).
    private static readonly HashSet<string> GroupingRules = new(System.StringComparer.Ordinal)
    {
        "media", "supports", "container", "layer", "scope", "starting-style", "document",
    };

    // Statement at-rules a component stylesheet can't hold: they must come first in a stylesheet.
    private static readonly HashSet<string> Rejected = new(System.StringComparer.Ordinal)
    {
        "import", "charset", "namespace",
    };

    /// <summary>Renames the classes in <paramref name="nodes"/>, adding each original name to <paramref name="classes"/>.</summary>
    /// <param name="suffix">Appended to every class name after a '-': the component's 8-character hash.</param>
    public static void Rename(List<CssNode> nodes, string suffix, ISet<string> classes) => Rename(nodes, suffix, classes, topLevel: true);

    private static void Rename(List<CssNode> nodes, string suffix, ISet<string> classes, bool topLevel)
    {
        foreach (var node in nodes)
        {
            switch (node)
            {
                case CssRule rule:
                    rule.Selector = RenameSelectorList(rule.Selector, suffix, classes, topLevel, rule);
                    Rename(rule.Body, suffix, classes, topLevel: false);
                    break;
                case CssAtRule at when Rejected.Contains(at.Name):
                    throw new StyleException(
                        "NWCS002",
                        $"'@{at.Name}' isn't allowed in component styles. Link the stylesheet as an asset (NwUiAsset) or from index.html instead.",
                        at.Origin,
                        at.Offset);
                case CssAtRule at when at.Body is not null && GroupingRules.Contains(at.Name):
                    Rename(at.Body, suffix, classes, topLevel);
                    break;

                // @keyframes, @font-face, @property, @page, @counter-style… and statements pass through.
            }
        }
    }

    internal static string RenameSelectorList(string list, string suffix, ISet<string> classes, bool topLevel, CssNode at)
    {
        var b = new StringBuilder();
        foreach (var selector in CssScoper.SplitTopLevel(list, ','))
        {
            if (b.Length > 0)
            {
                b.Append(',');
            }

            var trimmed = selector.Trim();
            var renamed = RenameSelector(trimmed, suffix, classes, at, out var local);
            if (topLevel && !local)
            {
                throw new StyleException(
                    "NWCS009",
                    $"'{trimmed}' names none of the component's classes, so it would style the whole page. Add a class of the component (.card {trimmed}), or write :global({trimmed}) if a page-wide rule is what you want.",
                    at.Origin,
                    at.Offset);
            }

            b.Append(renamed);
        }

        return b.ToString();
    }

    /// <summary>
    /// Renames the classes of one complex selector; <paramref name="local"/> says whether it had any, or a
    /// <c>:global()</c>.
    /// </summary>
    private static string RenameSelector(string s, string suffix, ISet<string> classes, CssNode at, out bool local)
    {
        local = false;
        var b = new StringBuilder(s.Length + 16);
        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (c is '"' or '\'')
            {
                var end = SkipString(s, i);
                b.Append(s, i, end - i);
                i = end;
            }
            else if (c == '\\' && i + 1 < s.Length)
            {
                b.Append(c).Append(s[i + 1]);
                i += 2;
            }
            else if (c == '[')
            {
                // Attribute selectors: [class~="x"] is matched as written.
                var end = SkipBracket(s, i);
                b.Append(s, i, end - i);
                i = end;
            }
            else if (c == ':' && StartsWith(s, i, ":global("))
            {
                var close = MatchingParen(s, i + 7);
                if (close < 0)
                {
                    throw new StyleException("NWCS001", "Missing ')' after ':global('.", at.Origin, at.Offset);
                }

                b.Append(s.Substring(i + 8, close - i - 8).Trim());
                i = close + 1;

                // Page-wide on purpose: a selector with :global() passes the "names a class" check.
                local = true;
            }
            else if (c == ':' && StartsWith(s, i, ":deep("))
            {
                throw new StyleException(
                    "NWCS010",
                    "':deep()' needs the scope attribute, so it only works in a <style scoped> block (with an NwUi whose templates have hooks for packages). Here, style a child component in its own stylesheet, or select it with :global() and a class it doesn't scope.",
                    at.Origin,
                    at.Offset);
            }
            else if (c == '&' && i + 1 < s.Length && IsNameChar(s[i + 1]))
            {
                throw new StyleException(
                    "NWCS003",
                    $"'&{ReadName(s, i + 1)}' joins '&' to a name, which only SCSS can do. Name the file .nwui.scss, or write the full class name.",
                    at.Origin,
                    at.Offset);
            }
            else if (c == '.' && i + 1 < s.Length && IsNameStart(s, i + 1))
            {
                var name = ReadName(s, i + 1);
                b.Append('.').Append(name).Append('-').Append(suffix);
                classes.Add(name);
                local = true;
                i += 1 + name.Length;
            }
            else
            {
                b.Append(c);
                i++;
            }
        }

        return b.ToString();
    }

    private static bool StartsWith(string s, int i, string value) =>
        string.Compare(s, i, value, 0, value.Length, System.StringComparison.OrdinalIgnoreCase) == 0;

    private static bool IsNameChar(char c) => char.IsLetterOrDigit(c) || c is '-' or '_' || c > 0x7f;

    /// <summary>A CSS identifier starts here: a letter, '_', '-' (not followed by a digit), or non-ASCII.</summary>
    private static bool IsNameStart(string s, int i)
    {
        var c = s[i];
        if (c == '-')
        {
            return i + 1 < s.Length && (char.IsLetter(s[i + 1]) || s[i + 1] is '-' or '_' || s[i + 1] > 0x7f);
        }

        return char.IsLetter(c) || c == '_' || c > 0x7f;
    }

    private static string ReadName(string s, int i)
    {
        var start = i;
        while (i < s.Length && IsNameChar(s[i]))
        {
            i++;
        }

        return s.Substring(start, i - start);
    }

    private static int SkipString(string s, int i)
    {
        var quote = s[i];
        i++;
        while (i < s.Length && s[i] != quote)
        {
            i += s[i] == '\\' ? 2 : 1;
        }

        return System.Math.Min(s.Length, i + 1);
    }

    private static int SkipBracket(string s, int i)
    {
        i++;
        while (i < s.Length && s[i] != ']')
        {
            i = s[i] is '"' or '\'' ? SkipString(s, i) : i + (s[i] == '\\' ? 2 : 1);
        }

        return System.Math.Min(s.Length, i + 1);
    }

    private static int MatchingParen(string s, int open)
    {
        var depth = 0;
        for (var i = open; i < s.Length; i++)
        {
            if (s[i] is '"' or '\'')
            {
                i = SkipString(s, i) - 1;
            }
            else if (s[i] == '(')
            {
                depth++;
            }
            else if (s[i] == ')' && --depth == 0)
            {
                return i;
            }
        }

        return -1;
    }
}

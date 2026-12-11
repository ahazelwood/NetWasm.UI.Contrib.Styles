using System.Collections.Generic;
using System.Text;

namespace NetWasm.UI.Contrib;

/// <summary>
/// Scopes a component's CSS to its elements: every selector's last compound gets the component's scope attribute
/// (<c>.title</c> becomes <c>.title[nw-…]</c>). <c>:deep(x)</c> moves the attribute to the compound before it and
/// leaves <c>x</c> unscoped; <c>:global(x)</c> leaves its compound unscoped. Nested rules are scoped the same way, so
/// native CSS nesting keeps working.
/// </summary>
/// <remarks>
/// Used for <c>&lt;style scoped&gt;</c> blocks: NetWasm.UI's template compiler puts the attribute on the component's
/// elements through its hooks for packages (<c>NwUiElementAttributes</c>). Side stylesheets and
/// <c>&lt;style module&gt;</c> scope by class names (<see cref="CssClassNames"/>). This class also holds the selector
/// splitting both use.
/// </remarks>
internal static class CssScoper
{
    // At-rules whose blocks hold style rules (scoped like the top level).
    private static readonly HashSet<string> GroupingRules = new(System.StringComparer.Ordinal)
    {
        "media", "supports", "container", "layer", "scope", "starting-style", "document",
    };

    // Statement at-rules a component stylesheet can't hold: they must come first in a stylesheet.
    private static readonly HashSet<string> Rejected = new(System.StringComparer.Ordinal)
    {
        "import", "charset", "namespace",
    };

    // Pseudo-elements written with one colon (CSS 2); the attribute goes before them too.
    private static readonly string[] LegacyPseudoElements = { ":before", ":after", ":first-line", ":first-letter" };

    public static void Scope(List<CssNode> nodes, string attribute)
    {
        foreach (var node in nodes)
        {
            switch (node)
            {
                case CssRule rule:
                    rule.Selector = ScopeSelectorList(rule.Selector, attribute, rule);
                    Scope(rule.Body, attribute);
                    break;
                case CssAtRule at when Rejected.Contains(at.Name):
                    throw new StyleException(
                        "NWCS002",
                        $"'@{at.Name}' isn't allowed in component styles. Link the stylesheet as an asset (NwUiAsset) or from index.html instead.",
                        at.Origin,
                        at.Offset);
                case CssAtRule at when at.Body is not null && GroupingRules.Contains(at.Name):
                    Scope(at.Body, attribute);
                    break;

                // @keyframes, @font-face, @property, @page, @counter-style… and statements pass through.
            }
        }
    }

    internal static string ScopeSelectorList(string list, string attribute, CssNode at)
    {
        var b = new StringBuilder();
        foreach (var selector in SplitTopLevel(list, ','))
        {
            if (b.Length > 0)
            {
                b.Append(',');
            }

            b.Append(ScopeSelector(selector.Trim(), attribute, at));
        }

        return b.ToString();
    }

    /// <summary>Scopes one complex selector (no top-level commas).</summary>
    private static string ScopeSelector(string selector, string attribute, CssNode at)
    {
        var parts = SplitCompounds(selector);

        // :deep(x): everything from it on is left as written; the attribute goes on the compound before it.
        var deepAt = -1;
        string? deepPrefix = null;
        string? deepInner = null;
        for (var i = 0; i < parts.Count && deepAt < 0; i++)
        {
            if (parts[i].IsCombinator)
            {
                continue;
            }

            var index = IndexOfPseudo(parts[i].Text, ":deep(");
            if (index >= 0)
            {
                var close = MatchingParen(parts[i].Text, index + 5);
                if (close < 0)
                {
                    throw new StyleException("NWCS001", "Missing ')' after ':deep('.", at.Origin, at.Offset);
                }

                deepAt = i;
                deepPrefix = parts[i].Text.Substring(0, index);
                deepInner = parts[i].Text.Substring(index + 6, close - index - 6).Trim() + parts[i].Text.Substring(close + 1);
            }
        }

        var scopedEnd = deepAt < 0 ? parts.Count : deepAt;
        var compounds = new List<string>();
        for (var i = 0; i < scopedEnd; i++)
        {
            compounds.Add(parts[i].IsCombinator ? null! : UnwrapGlobal(parts[i].Text, at, out _));
        }

        // The compound that gets the attribute: the :deep prefix, else the last one that isn't :global(…).
        var target = -1;
        if (deepPrefix is { Length: > 0 })
        {
            parts.Insert(deepAt, new Part(deepPrefix, false));
            compounds.Add(deepPrefix);
            scopedEnd++;
            deepAt++;
            target = scopedEnd - 1;
        }
        else
        {
            for (var i = scopedEnd - 1; i >= 0 && target < 0; i--)
            {
                if (!parts[i].IsCombinator)
                {
                    UnwrapGlobal(parts[i].Text, at, out var isGlobal);
                    if (!isGlobal)
                    {
                        target = i;
                    }
                }
            }
        }

        var b = new StringBuilder();
        for (var i = 0; i < scopedEnd; i++)
        {
            if (parts[i].IsCombinator)
            {
                b.Append(parts[i].Text);
                continue;
            }

            b.Append(i == target ? AddAttribute(compounds[i], attribute, at) : compounds[i]);
        }

        if (deepAt >= 0)
        {
            if (target < 0 && deepPrefix is not { Length: > 0 })
            {
                // ':deep(.x)' alone, or after only :global() compounds: the scope is an ancestor.
                if (b.Length > 0 && b[b.Length - 1] != ' ')
                {
                    b.Append(' ');
                }

                b.Append('[').Append(attribute).Append(']');
            }

            if (deepInner!.Length > 0)
            {
                while (b.Length > 0 && b[b.Length - 1] == ' ')
                {
                    b.Length--;
                }

                b.Append(b.Length > 0 ? " " : string.Empty).Append(deepInner);
            }

            for (var i = deepAt + 1; i < parts.Count; i++)
            {
                b.Append(parts[i].Text);
            }
        }

        return b.ToString().Trim();
    }

    /// <summary>A compound selector with the attribute added before any pseudo-element.</summary>
    private static string AddAttribute(string compound, string attribute, CssNode at)
    {
        if (compound.Length > 1 && compound[0] == '&' && (char.IsLetterOrDigit(compound[1]) || compound[1] is '-' or '_'))
        {
            throw new StyleException(
                "NWCS003",
                $"'{compound}' joins '&' to a name, which only SCSS can do. Name the file .nwui.scss, or write the full class name.",
                at.Origin,
                at.Offset);
        }

        var insert = IndexOfPseudo(compound, "::");
        foreach (var legacy in LegacyPseudoElements)
        {
            var i = IndexOfPseudo(compound, legacy);
            if (i >= 0 && (insert < 0 || i < insert) && !IsPrefixOfLongerName(compound, i + legacy.Length))
            {
                insert = i;
            }
        }

        var attr = "[" + attribute + "]";
        return insert < 0 ? compound + attr : compound.Insert(insert, attr);
    }

    private static bool IsPrefixOfLongerName(string s, int end) =>
        end < s.Length && (char.IsLetterOrDigit(s[end]) || s[end] is '-' or '_');

    /// <summary>A compound that is <c>:global(x)</c> (possibly with more after it) becomes <c>x…</c>.</summary>
    private static string UnwrapGlobal(string compound, CssNode at, out bool isGlobal)
    {
        var index = IndexOfPseudo(compound, ":global(");
        if (index < 0)
        {
            isGlobal = false;
            return compound;
        }

        var close = MatchingParen(compound, index + 7);
        if (close < 0)
        {
            throw new StyleException("NWCS001", "Missing ')' after ':global('.", at.Origin, at.Offset);
        }

        isGlobal = true;
        return compound.Substring(0, index) + compound.Substring(index + 8, close - index - 8).Trim() + compound.Substring(close + 1);
    }

    /// <summary>The index of <paramref name="pseudo"/> outside brackets, parentheses and strings; -1 if absent.</summary>
    private static int IndexOfPseudo(string s, string pseudo)
    {
        var depth = 0;
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c is '"' or '\'')
            {
                i = SkipString(s, i) - 1;
                continue;
            }

            if (c == '\\')
            {
                i++;
                continue;
            }

            if (c is '(' or '[')
            {
                depth++;
            }
            else if (c is ')' or ']')
            {
                depth--;
            }
            else if (depth == 0 && string.Compare(s, i, pseudo, 0, pseudo.Length, System.StringComparison.OrdinalIgnoreCase) == 0)
            {
                // '::' must not match the second colon of a pseudo-element found earlier, nor ':x' inside '::x'.
                if (pseudo[0] == ':' && pseudo.Length > 1 && pseudo[1] != ':' && i > 0 && s[i - 1] == ':')
                {
                    continue;
                }

                return i;
            }
        }

        return -1;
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

    internal readonly struct Part
    {
        public Part(string text, bool isCombinator)
        {
            Text = text;
            IsCombinator = isCombinator;
        }

        public string Text { get; }
        public bool IsCombinator { get; }
    }

    /// <summary>
    /// Splits a complex selector into compounds and combinators (' ', ' > ', ' + ', ' ~ '), outside brackets,
    /// parentheses and strings. A leading combinator (a relative selector in a nested rule) is kept.
    /// </summary>
    internal static List<Part> SplitCompounds(string selector)
    {
        var parts = new List<Part>();
        var current = new StringBuilder();
        var depth = 0;
        var i = 0;

        void FlushCompound()
        {
            if (current.Length > 0)
            {
                parts.Add(new Part(current.ToString(), false));
                current.Clear();
            }
        }

        while (i < selector.Length)
        {
            var c = selector[i];
            if (c is '"' or '\'')
            {
                var end = SkipString(selector, i);
                current.Append(selector, i, end - i);
                i = end;
                continue;
            }

            if (c == '\\' && i + 1 < selector.Length)
            {
                current.Append(c).Append(selector[i + 1]);
                i += 2;
                continue;
            }

            if (c is '(' or '[')
            {
                depth++;
            }
            else if (c is ')' or ']')
            {
                depth--;
            }

            if (depth == 0 && (char.IsWhiteSpace(c) || c is '>' or '+' or '~'))
            {
                // A run of whitespace and at most one combinator character.
                var combinator = ' ';
                while (i < selector.Length && (char.IsWhiteSpace(selector[i]) || selector[i] is '>' or '+' or '~'))
                {
                    if (selector[i] is '>' or '+' or '~')
                    {
                        combinator = selector[i];
                    }

                    i++;
                }

                FlushCompound();
                if (i < selector.Length || combinator != ' ')
                {
                    parts.Add(new Part(combinator == ' ' ? " " : " " + combinator + " ", true));
                }

                continue;
            }

            current.Append(c);
            i++;
        }

        FlushCompound();
        if (parts.Count > 0 && parts[0].IsCombinator && parts[0].Text == " ")
        {
            parts.RemoveAt(0);
        }

        return parts;
    }

    /// <summary>Splits on <paramref name="separator"/> outside brackets, parentheses and strings.</summary>
    internal static List<string> SplitTopLevel(string text, char separator)
    {
        var result = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c is '"' or '\'')
            {
                i = SkipString(text, i) - 1;
            }
            else if (c == '\\')
            {
                i++;
            }
            else if (c is '(' or '[' or '{')
            {
                depth++;
            }
            else if (c is ')' or ']' or '}')
            {
                depth--;
            }
            else if (c == separator && depth == 0)
            {
                result.Add(text.Substring(start, i - start));
                start = i + 1;
            }
        }

        result.Add(text.Substring(start));
        return result;
    }
}

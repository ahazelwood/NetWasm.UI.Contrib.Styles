using System.Collections.Generic;
using System.Text;

namespace NetWasm.UI.Contrib.Styles;

/// <summary>
/// C# names for generated code. The namespace rules follow NetWasm.UI's template compiler, so a component's
/// <c>CardCss</c> class lands in the same namespace as <c>Card</c>.
/// </summary>
internal static class Identifiers
{
    private static readonly HashSet<string> Keywords = new(System.StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const",
        "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern",
        "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface",
        "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override",
        "params", "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
        "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof",
        "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile", "while",
    };

    private static bool IsIdentStart(char c) => char.IsLetter(c) || c == '_';

    private static bool IsIdentPart(char c) => char.IsLetterOrDigit(c) || c == '_';

    /// <summary>A CSS class name as a C# member: <c>card-title</c> becomes <c>CardTitle</c>, <c>2col</c> <c>_2col</c>.</summary>
    public static string Pascal(string cssClass)
    {
        var b = new StringBuilder();
        var upper = true;
        foreach (var c in cssClass)
        {
            if (!IsIdentPart(c) || c == '_')
            {
                upper = true;
                continue;
            }

            b.Append(upper ? char.ToUpperInvariant(c) : c);
            upper = false;
        }

        if (b.Length == 0 || !IsIdentStart(b[0]))
        {
            b.Insert(0, '_');
        }

        return b.ToString();
    }

    /// <summary>A name as NetWasm.UI's template compiler makes it safe: other characters become '_', keywords get '@'.</summary>
    public static string Safe(string name)
    {
        var b = new StringBuilder();
        foreach (var c in name)
        {
            b.Append(IsIdentPart(c) ? c : '_');
        }

        if (b.Length == 0 || !IsIdentStart(b[0]))
        {
            b.Insert(0, '_');
        }

        var s = b.ToString();
        return Keywords.Contains(s) ? "@" + s : s;
    }

    /// <summary>The file name without its last extension (<c>Card.nwui</c> → <c>Card</c>).</summary>
    public static string FileStem(string path)
    {
        var start = System.Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\')) + 1;
        var name = path.Substring(start);
        var dot = name.LastIndexOf('.');
        return dot > 0 ? name.Substring(0, dot) : name;
    }

    /// <summary>The root namespace followed by the component's folders below the project directory.</summary>
    public static string Namespace(string? rootNamespace, string componentPath, string? projectDir)
    {
        var ns = rootNamespace ?? string.Empty;
        var relative = StyleScope.RelativePath(componentPath, projectDir);
        var cut = relative.LastIndexOf('/');
        if (cut <= 0 || string.IsNullOrEmpty(projectDir))
        {
            return ns;
        }

        foreach (var part in relative.Substring(0, cut).Split(new[] { '/' }, System.StringSplitOptions.RemoveEmptyEntries))
        {
            ns = ns.Length == 0 ? Safe(part) : ns + "." + Safe(part);
        }

        return ns;
    }
}

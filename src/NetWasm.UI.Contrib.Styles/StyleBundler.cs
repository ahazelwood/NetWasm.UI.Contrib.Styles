using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace NetWasm.UI.Contrib;

/// <summary>An error or warning about a stylesheet, at a file, line and column.</summary>
internal sealed class StyleDiagnostic
{
    public StyleDiagnostic(string code, string message, string file, int line, int column, bool isWarning)
    {
        Code = code;
        Message = message;
        File = file;
        Line = line;
        Column = column;
        IsWarning = isWarning;
    }

    public string Code { get; }
    public string Message { get; }
    public string File { get; }
    public int Line { get; }
    public int Column { get; }
    public bool IsWarning { get; }

    public override string ToString() => $"{File}({Line},{Column}): {(IsWarning ? "warning" : "error")} {Code}: {Message}";
}

/// <summary>
/// Builds a project's component styles from its side stylesheets (<c>Card.nwui.css</c>, <c>Card.nwui.scss</c> next to
/// <c>Card.nwui</c>): one stylesheet with every component's classes renamed, and C# constants holding the new names
/// (<c>CardCss.Title</c>), in the component's namespace.
/// </summary>
internal static class StyleBundler
{
    private static readonly Regex NamespaceDirective = new(
        @"^[ \t]*@namespace[ \t]+(?<ns>[A-Za-z_][A-Za-z0-9_.]*)",
        RegexOptions.Multiline | RegexOptions.CultureInvariant);

    public sealed class Result
    {
        public Result(string css, string code, List<StyleDiagnostic> diagnostics)
        {
            Css = css;
            Code = code;
            Diagnostics = diagnostics;
        }

        /// <summary>The stylesheet; empty when no side stylesheet has rules.</summary>
        public string Css { get; }

        /// <summary>The generated C# (the class-name constants); empty when there are none.</summary>
        public string Code { get; }

        public List<StyleDiagnostic> Diagnostics { get; }
    }

    /// <param name="templates">The project's <c>.nwui</c> files: full path and text (for the component's namespace).</param>
    /// <param name="sideFiles">Its side stylesheets: full path and text.</param>
    /// <param name="rootNamespace">The project's root namespace, as NetWasm.UI's template compiler uses it.</param>
    /// <param name="loadPaths">Extra folders for SCSS <c>@use</c> and <c>@import</c>.</param>
    /// <param name="readFile">Reads a partial, or returns null when it doesn't exist.</param>
    /// <param name="compiled">
    /// Side files compiled by another tool (a side file's <c>CompiledCss</c> metadata): side file path to the compiled
    /// CSS's path. For these, the text in <paramref name="sideFiles"/> is the compiled CSS, read as plain CSS, and its
    /// diagnostics are at the compiled file.
    /// </param>
    /// <param name="styleBlocks">
    /// Read the templates' top-level <c>&lt;style&gt;</c> blocks too. Only with a NetWasm.UI whose template compiler
    /// leaves them to this package (<c>NetWasmUIHooksVersion</c>); without, a block is NetWasm.UI's own error.
    /// </param>
    public static Result Bundle(
        IEnumerable<(string Path, string Text)> templates,
        IEnumerable<(string Path, string Text)> sideFiles,
        string? assemblyName,
        string? projectDir,
        string? rootNamespace,
        IReadOnlyList<string> loadPaths,
        System.Func<string, string?> readFile,
        IReadOnlyDictionary<string, string>? compiled = null,
        bool styleBlocks = false)
    {
        var diagnostics = new List<StyleDiagnostic>();
        var css = new StringBuilder();
        var code = new StringBuilder();

        var components = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
        foreach (var (path, text) in templates)
        {
            components[path] = text;
        }

        // Side files by component, in project-relative path order, so the output doesn't depend on item order.
        var byComponent = new SortedDictionary<string, List<(string Path, string Text)>>(System.StringComparer.Ordinal);
        var owners = new Dictionary<string, string>(System.StringComparer.Ordinal);
        foreach (var side in sideFiles)
        {
            var owner = side.Path.Substring(0, side.Path.LastIndexOf('.'));
            if (!components.ContainsKey(owner))
            {
                var name = System.IO.Path.GetFileName(side.Path);
                diagnostics.Add(new StyleDiagnostic(
                    "NWCS008",
                    $"'{name}' styles a component, but there is no '{name.Substring(0, name.LastIndexOf('.'))}' next to it, so it is left out.",
                    side.Path,
                    1,
                    1,
                    isWarning: true));
                continue;
            }

            var key = StyleScope.RelativePath(owner, projectDir).ToUpperInvariant();
            owners[key] = owner;
            if (!byComponent.TryGetValue(key, out var list))
            {
                byComponent[key] = list = new List<(string, string)>();
            }

            list.Add(side);
        }

        // Templates with <style> blocks, also by project-relative path.
        var blocksOf = new Dictionary<string, List<StyleBlock>>(System.StringComparer.Ordinal);
        if (styleBlocks)
        {
            foreach (var pair in components)
            {
                List<StyleBlock> found;
                try
                {
                    found = StyleBlocks.Find(pair.Value, new StyleSource(pair.Key, pair.Value, 0));
                }
                catch (StyleException ex)
                {
                    Report(ex, diagnostics, null);
                    continue;
                }

                if (found.Count == 0)
                {
                    continue;
                }

                var key = StyleScope.RelativePath(pair.Key, projectDir).ToUpperInvariant();
                owners[key] = pair.Key;
                blocksOf[key] = found;
                if (!byComponent.ContainsKey(key))
                {
                    byComponent[key] = new List<(string, string)>();
                }
            }
        }

        foreach (var entry in byComponent)
        {
            var component = owners[entry.Key];
            var template = components[component];
            var suffix = StyleScope.Suffix(assemblyName, component, projectDir);
            var classes = new SortedSet<string>(System.StringComparer.Ordinal);
            var sides = entry.Value;
            sides.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
            foreach (var (sidePath, sideText) in sides)
            {
                var label = StyleScope.RelativePath(sidePath, projectDir);
                if (compiled != null && compiled.TryGetValue(sidePath, out var compiledPath))
                {
                    Compile(sideText, new StyleSource(compiledPath, sideText, 0), false, Mode.Rename, suffix, classes, label, css, loadPaths, readFile, diagnostics, label);
                    continue;
                }

                var isScss = sidePath.EndsWith(".scss", System.StringComparison.OrdinalIgnoreCase);
                Compile(sideText, new StyleSource(sidePath, sideText, 0), isScss, Mode.Rename, suffix, classes, label, css, loadPaths, readFile, diagnostics);
            }

            var moduleBlock = false;
            if (blocksOf.TryGetValue(entry.Key, out var blocks))
            {
                var name = StyleScope.RelativePath(component, projectDir);
                foreach (var block in blocks)
                {
                    var at = new StyleSource(component, template, block.ContentOffset);
                    switch (block.Kind)
                    {
                        case StyleBlockKind.Module:
                            moduleBlock = true;
                            Compile(block.Content, at, block.IsScss, Mode.Rename, suffix, classes, name + " <style module>", css, loadPaths, readFile, diagnostics);
                            break;
                        case StyleBlockKind.Scoped:
                            Compile(block.Content, at, block.IsScss, Mode.Scope, "nw-" + suffix, classes, name + " <style scoped>", css, loadPaths, readFile, diagnostics);
                            break;
                        default:
                            Compile(block.Content, at, block.IsScss, Mode.None, suffix, classes, name + " <style>", css, loadPaths, readFile, diagnostics);
                            break;
                    }
                }
            }

            if (classes.Count > 0)
            {
                var from = sides.Count > 0 ? sides[0].Path : component;
                WriteConstants(component, template, from, moduleBlock && sides.Count == 0 ? " <style module>" : string.Empty, projectDir, rootNamespace, suffix, classes, code, diagnostics);
            }
        }

        var source = code.Length == 0
            ? string.Empty
            : "// <auto-generated/>\n// Class names of the project's component styles, from NwUi.Contrib.Styles.\n#nullable enable\n" + code;
        return new Result(css.ToString(), source, diagnostics);
    }

    private enum Mode
    {
        /// <summary>Classes renamed with the component's suffix (side files, <c>&lt;style module&gt;</c>).</summary>
        Rename,

        /// <summary>Selectors get the component's scope attribute (<c>&lt;style scoped&gt;</c>); the suffix is the attribute.</summary>
        Scope,

        /// <summary>Written as it is (<c>&lt;style&gt;</c>).</summary>
        None,
    }

    private static void Compile(
        string text,
        StyleSource source,
        bool isScss,
        Mode mode,
        string suffix,
        ISet<string> classes,
        string label,
        StringBuilder output,
        IReadOnlyList<string> loadPaths,
        System.Func<string, string?> readFile,
        List<StyleDiagnostic> diagnostics,
        string? compiledFrom = null)
    {
        try
        {
            var nodes = CssParser.Parse(text, source, isScss);
            if (isScss)
            {
                nodes = ScssCompiler.Compile(nodes, loadPaths, readFile);
            }

            if (mode == Mode.Rename)
            {
                CssClassNames.Rename(nodes, suffix, classes);
            }
            else if (mode == Mode.Scope)
            {
                CssScoper.Scope(nodes, suffix);
            }

            if (nodes.Count == 0)
            {
                return;
            }

            output.Append("/* ").Append(label.Replace("*/", "* /")).Append(" */\n");
            CssWriter.Write(nodes, output);
        }
        catch (StyleException ex)
        {
            Report(ex, diagnostics, compiledFrom);
        }
    }

    private static void Report(StyleException ex, List<StyleDiagnostic> diagnostics, string? compiledFrom)
    {
        var (line, column) = ex.Origin.Position(ex.Offset);
        var message = compiledFrom == null ? ex.Message : $"{ex.Message} (in the CSS compiled from {compiledFrom})";
        diagnostics.Add(new StyleDiagnostic(ex.Code, message, ex.Origin.Path, line, column, isWarning: false));
    }

    /// <summary>
    /// <c>internal static partial class CardCss { public const string Title = "title-…"; }</c>, in the namespace
    /// NetWasm.UI's template compiler gives <c>Card</c>: its <c>@namespace</c>, else the root namespace and folders.
    /// </summary>
    private static void WriteConstants(
        string component,
        string template,
        string firstSide,
        string fromSuffix,
        string? projectDir,
        string? rootNamespace,
        string suffix,
        SortedSet<string> classes,
        StringBuilder code,
        List<StyleDiagnostic> diagnostics)
    {
        var names = new SortedDictionary<string, string>(System.StringComparer.Ordinal);
        foreach (var cls in classes)
        {
            var member = Identifiers.Pascal(cls);
            if (names.TryGetValue(member, out var other))
            {
                diagnostics.Add(new StyleDiagnostic(
                    "NWCS011",
                    $"The classes '{other}' and '{cls}' would both be the constant '{member}'. Rename one of them.",
                    firstSide,
                    1,
                    1,
                    isWarning: false));
                return;
            }

            names[member] = cls;
        }

        var match = NamespaceDirective.Match(template);
        var ns = match.Success ? match.Groups["ns"].Value : Identifiers.Namespace(rootNamespace, component, projectDir);
        var stem = Identifiers.FileStem(component);
        var type = Identifiers.Safe(stem).TrimStart('@') + "Css";
        var indent = string.IsNullOrEmpty(ns) ? string.Empty : "    ";

        code.Append('\n');
        if (indent.Length > 0)
        {
            code.Append("namespace ").Append(ns).Append("\n{\n");
        }

        code.Append(indent).Append("/// <summary>The scoped class names of ").Append(Xml(stem))
            .Append(", from ").Append(Xml(System.IO.Path.GetFileName(firstSide) + fromSuffix)).Append(".</summary>\n");
        code.Append(indent).Append("[global::System.CodeDom.Compiler.GeneratedCode(\"NwUi.Contrib.Styles\", null)]\n");
        code.Append(indent).Append("internal static partial class ").Append(type).Append('\n').Append(indent).Append("{\n");
        foreach (var pair in names)
        {
            code.Append(indent).Append("    /// <summary><c>.").Append(Xml(pair.Value)).Append("</c></summary>\n");
            code.Append(indent).Append("    public const string ").Append(pair.Key).Append(" = \"")
                .Append(pair.Value.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('-').Append(suffix).Append("\";\n");
        }

        code.Append(indent).Append("}\n");
        if (indent.Length > 0)
        {
            code.Append("}\n");
        }
    }

    private static string Xml(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}

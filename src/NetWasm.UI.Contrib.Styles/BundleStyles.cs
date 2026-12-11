using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace NetWasm.UI.Contrib;

/// <summary>
/// Writes a project's component stylesheet (<c>&lt;Assembly&gt;.styles.css</c>) from its side stylesheets, and the C#
/// constants with the scoped class names. Run by build/NwUi.Contrib.Styles.targets; see the README.
/// </summary>
public sealed class BundleStyles : Task
{
    /// <summary>The project's <c>.nwui</c> files (a side stylesheet belongs to one; its <c>@namespace</c> is read).</summary>
    public ITaskItem[] Templates { get; set; } = System.Array.Empty<ITaskItem>();

    /// <summary>
    /// Side stylesheets: <c>X.nwui.css</c> and <c>X.nwui.scss</c>. With <c>CompiledCss</c> metadata (set by a package
    /// such as NwUi.Contrib.Styles.Sass), that file is read as plain CSS in place of the side file.
    /// </summary>
    public ITaskItem[] SideFiles { get; set; } = System.Array.Empty<ITaskItem>();

    /// <summary>Extra folders for SCSS <c>@use</c> and <c>@import</c>.</summary>
    public ITaskItem[] LoadPaths { get; set; } = System.Array.Empty<ITaskItem>();

    /// <summary>The project directory: component paths are relative to it in scope names.</summary>
    [Required]
    public string ProjectDirectory { get; set; } = string.Empty;

    /// <summary>The assembly name: part of every scope name.</summary>
    [Required]
    public string AssemblyName { get; set; } = string.Empty;

    /// <summary>The root namespace, for the generated classes of components without <c>@namespace</c>.</summary>
    public string RootNamespace { get; set; } = string.Empty;

    /// <summary>The C# file to write with the class-name constants.</summary>
    [Required]
    public string CodeFile { get; set; } = string.Empty;

    /// <summary>The stylesheet to write (empty when the side stylesheets have no rules).</summary>
    [Required]
    public string OutputFile { get; set; } = string.Empty;

    /// <summary>
    /// Read the templates' top-level <c>&lt;style&gt;</c> blocks too: true with a NetWasm.UI whose template compiler
    /// leaves them to this package (the targets check <c>NetWasmUIHooksVersion</c>).
    /// </summary>
    public bool StyleBlocks { get; set; }

    /// <summary>The stylesheet, when one was written.</summary>
    [Output]
    public ITaskItem? StyleSheet { get; set; }

    public override bool Execute()
    {
        var templates = new List<(string, string)>();
        foreach (var item in Templates)
        {
            var path = item.GetMetadata("FullPath");
            templates.Add((path, File.ReadAllText(path)));
        }

        var sides = new List<(string, string)>();
        Dictionary<string, string>? compiled = null;
        foreach (var item in SideFiles)
        {
            var path = item.GetMetadata("FullPath");
            var compiledCss = item.GetMetadata("CompiledCss");
            if (compiledCss.Length == 0)
            {
                sides.Add((path, File.ReadAllText(path)));
                continue;
            }

            compiledCss = Path.GetFullPath(Path.Combine(ProjectDirectory, compiledCss));
            if (!File.Exists(compiledCss))
            {
                Log.LogError(null, null, null, path, 0, 0, 0, 0, $"The CSS compiled from this file ('{compiledCss}') doesn't exist.");
                continue;
            }

            compiled ??= new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
            compiled[path] = compiledCss;
            sides.Add((path, File.ReadAllText(compiledCss)));
        }

        var loadPaths = new List<string>();
        foreach (var item in LoadPaths)
        {
            loadPaths.Add(item.GetMetadata("FullPath"));
        }

        var result = StyleBundler.Bundle(
            templates,
            sides,
            AssemblyName,
            ProjectDirectory,
            RootNamespace,
            loadPaths,
            static path => File.Exists(path) ? File.ReadAllText(path) : null,
            compiled,
            StyleBlocks);

        foreach (var d in result.Diagnostics)
        {
            if (d.IsWarning)
            {
                Log.LogWarning(null, d.Code, null, d.File, d.Line, d.Column, 0, 0, d.Message);
            }
            else
            {
                Log.LogError(null, d.Code, null, d.File, d.Line, d.Column, 0, 0, d.Message);
            }
        }

        if (Log.HasLoggedErrors)
        {
            return false;
        }

        // Both files are always written (the stylesheet is declared as an asset before the build runs), and only when
        // they change, so unchanged output keeps its timestamp.
        Write(OutputFile, result.Css);
        Write(CodeFile, result.Code);
        StyleSheet = new TaskItem(OutputFile);
        return true;
    }

    private static void Write(string path, string text)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (!File.Exists(path) || File.ReadAllText(path) != text)
        {
            File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
    }
}

using System.Collections.Generic;
using System.IO;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace NetWasm.UI.Contrib;

/// <summary>
/// The templates with a <c>&lt;style scoped&gt;</c> block, each with its scope attribute (<c>ScopeAttribute</c>
/// metadata, <c>nw-</c> and 8 characters), for build/NwUi.Contrib.Styles.targets to put on the template's elements
/// through NetWasm.UI's <c>NwUiElementAttributes</c>. It only reads the templates, so it runs on every build, design-time
/// builds included, while <see cref="BundleStyles"/> runs only when its inputs change. Errors in a block are left to
/// <see cref="BundleStyles"/>.
/// </summary>
public sealed class FindScopedTemplates : Task
{
    /// <summary>The project's <c>.nwui</c> files.</summary>
    public ITaskItem[] Templates { get; set; } = System.Array.Empty<ITaskItem>();

    /// <summary>The project directory: component paths are relative to it in scope names.</summary>
    [Required]
    public string ProjectDirectory { get; set; } = string.Empty;

    /// <summary>The assembly name: part of every scope name.</summary>
    [Required]
    public string AssemblyName { get; set; } = string.Empty;

    /// <summary>The templates (the items passed in) that have a scoped block, with <c>ScopeAttribute</c>.</summary>
    [Output]
    public ITaskItem[] Scoped { get; set; } = System.Array.Empty<ITaskItem>();

    public override bool Execute()
    {
        var scoped = new List<ITaskItem>();
        foreach (var item in Templates)
        {
            var path = item.GetMetadata("FullPath");
            if (!File.Exists(path))
            {
                continue;
            }

            var text = File.ReadAllText(path);
            if (text.IndexOf("<style", System.StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }

            List<StyleBlock> blocks;
            try
            {
                blocks = StyleBlocks.Find(text, new StyleSource(path, text, 0));
            }
            catch (StyleException)
            {
                continue;
            }

            if (blocks.Exists(b => b.Kind == StyleBlockKind.Scoped))
            {
                var result = new TaskItem(item);
                result.SetMetadata("ScopeAttribute", StyleScope.Name(AssemblyName, path, ProjectDirectory));
                scoped.Add(result);
            }
        }

        Scoped = scoped.ToArray();
        return true;
    }
}

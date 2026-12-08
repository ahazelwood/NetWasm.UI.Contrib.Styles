namespace NetWasm.UI.Contrib.Styles;

/// <summary>
/// A component's scope name: <c>nw-</c> and 8 base-36 characters, a hash of the assembly name and the component's
/// project-relative path. Its 8 characters are the suffix of the component's class names
/// (<see cref="CssClassNames"/>); the whole name is the attribute that attribute scoping (<see cref="CssScoper"/>) will
/// use once NetWasm.UI's template compiler can add it to a component's elements.
/// </summary>
internal static class StyleScope
{
    /// <summary>The attribute name for <paramref name="path"/> (a <c>.nwui</c> file) in <paramref name="projectDir"/>.</summary>
    public static string Name(string? assemblyName, string path, string? projectDir) =>
        NameOf((assemblyName ?? string.Empty) + "|" + RelativePath(path, projectDir));

    /// <summary>The class-name suffix for <paramref name="path"/>: the 8 characters after <c>nw-</c>.</summary>
    public static string Suffix(string? assemblyName, string path, string? projectDir) =>
        Name(assemblyName, path, projectDir).Substring(3);

    internal static string NameOf(string key)
    {
        // FNV-1a, 64-bit, over the UTF-16 code units: stable across runs, processes and platforms.
        var hash = 14695981039346656037UL;
        foreach (var c in key)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }

        const string Digits = "0123456789abcdefghijklmnopqrstuvwxyz";
        var chars = new char[8];
        for (var i = chars.Length - 1; i >= 0; i--)
        {
            chars[i] = Digits[(int)(hash % 36)];
            hash /= 36;
        }

        return "nw-" + new string(chars);
    }

    /// <summary>
    /// <paramref name="path"/> relative to <paramref name="projectDir"/> with '/' separators; the file name alone when the
    /// file is outside the project (or there is no project directory). Compared as strings, so the result does not
    /// depend on the OS the build runs on.
    /// </summary>
    public static string RelativePath(string path, string? projectDir)
    {
        var file = path.Replace('\\', '/');
        if (!string.IsNullOrEmpty(projectDir))
        {
            var root = projectDir!.Replace('\\', '/').TrimEnd('/') + "/";
            if (file.StartsWith(root, System.StringComparison.OrdinalIgnoreCase))
            {
                return file.Substring(root.Length);
            }
        }

        var cut = file.LastIndexOf('/');
        return cut < 0 ? file : file.Substring(cut + 1);
    }
}

using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace NetWasm.UI.Contrib;

/// <summary>
/// Compiles <c>.nwui.scss</c> side files with Dart Sass, each to the file its <c>CompiledCss</c> metadata names, for
/// NetWasm.UI.Contrib.Styles to bundle in place of the side file. Run by build/NetWasm.UI.Contrib.Styles.Sass.targets;
/// see docs/sass.md.
/// </summary>
public sealed class CompileSass : Task
{
    /// <summary>The side files, each with <c>CompiledCss</c>: where its CSS goes.</summary>
    public ITaskItem[] SideFiles { get; set; } = System.Array.Empty<ITaskItem>();

    /// <summary>Folders for <c>@use</c> and <c>@import</c> (NetWasmUIContribStylesScssLoadPaths).</summary>
    public ITaskItem[] LoadPaths { get; set; } = System.Array.Empty<ITaskItem>();

    /// <summary>The project folder: Sass runs there.</summary>
    [Required]
    public string ProjectDirectory { get; set; } = string.Empty;

    /// <summary>A Sass to run instead of the downloaded Dart Sass (NetWasmUIContribStylesSassExecutable).</summary>
    public string? Executable { get; set; }

    /// <summary>More arguments for Sass, as written on a command line (NetWasmUIContribStylesSassArguments).</summary>
    public string? Arguments { get; set; }

    /// <summary>The pinned Dart Sass version.</summary>
    public string Version { get; set; } = string.Empty;

    /// <summary>One item per platform (<c>linux-x64</c>), with <c>File</c> and <c>Sha256</c> metadata.</summary>
    public ITaskItem[] Archives { get; set; } = System.Array.Empty<ITaskItem>();

    /// <summary>The release downloads, without the version (…/sass/dart-sass/releases/download).</summary>
    public string DownloadUrl { get; set; } = string.Empty;

    /// <summary>Where Dart Sass is unpacked, under &lt;version&gt;/&lt;platform&gt;.</summary>
    public string CacheDirectory { get; set; } = string.Empty;

    /// <summary>How long Sass may run, in milliseconds.</summary>
    public int Timeout { get; set; } = 10 * 60 * 1000;

    public override bool Execute()
    {
        if (SideFiles.Length == 0)
        {
            return true;
        }

        string fileName;
        var arguments = new List<string>();
        try
        {
            if (!string.IsNullOrEmpty(Executable))
            {
                fileName = Executable!;
            }
            else
            {
                var archives = new List<SassArchive>();
                foreach (var item in Archives)
                {
                    archives.Add(new SassArchive(item.ItemSpec, item.GetMetadata("File"), item.GetMetadata("Sha256")));
                }

                var archive = DartSass.Select(archives, DartSass.CurrentPlatform());
                var folder = DartSass.Acquire(archive, Version, CacheDirectory, DownloadUrl, m => Log.LogMessage(MessageImportance.High, m));
                var (dart, snapshot) = DartSass.Files(folder);
                fileName = dart;
                arguments.Add(snapshot);
            }
        }
        catch (SassSetupException ex)
        {
            Log.LogError(null, ex.Code, null, null, 0, 0, 0, 0, ex.Message);
            return false;
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException || ex is InvalidDataException)
        {
            Log.LogError(null, "NWCS103", null, null, 0, 0, 0, 0, $"Couldn't set up Dart Sass in '{CacheDirectory}': {ex.Message} To use another folder, set NetWasmUIContribStylesSassCacheDirectory.");
            return false;
        }

        var directory = Path.GetFullPath(ProjectDirectory);
        arguments.AddRange(Options(LoadPaths));
        var pairs = new List<(string Side, string Css)>();
        foreach (var item in SideFiles)
        {
            var side = item.GetMetadata("FullPath");
            var css = Path.GetFullPath(Path.Combine(directory, item.GetMetadata("CompiledCss")));
            pairs.Add((side, css));

            // A file that fails must not be left behind from an earlier build, looking up to date.
            if (File.Exists(css))
            {
                File.Delete(css);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(css)!);

            // Relative where possible: a Windows drive letter's colon would read as Sass's input:output separator.
            arguments.Add(Relative(side, directory) + ":" + Relative(css, directory));
        }

        var commandLine = CommandLine.Join(arguments);
        if (!string.IsNullOrWhiteSpace(Arguments))
        {
            commandLine += " " + Arguments!.Trim();
        }

        Log.LogMessage(MessageImportance.Low, $"{fileName} {commandLine}");
        int exitCode;
        string stderr;
        try
        {
            (exitCode, stderr) = Run(fileName, commandLine, directory);
        }
        catch (System.Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is IOException || ex is System.TimeoutException)
        {
            Log.LogError(null, "NWCS101", null, null, 0, 0, 0, 0, $"Couldn't run Sass ('{fileName}'): {ex.Message}");
            return false;
        }

        var messages = SassOutput.Parse(stderr, directory);
        foreach (var m in messages)
        {
            switch (m.Kind)
            {
                case SassMessageKind.Error:
                    Log.LogError(null, "NWCS101", null, m.File, m.Line, m.Column, 0, 0, m.Message);
                    break;
                case SassMessageKind.Warning:
                    Log.LogWarning(null, "NWCS102", null, m.File, m.Line, m.Column, 0, 0, m.Message);
                    break;
                default:
                    Log.LogMessage(MessageImportance.High, $"{m.File}({m.Line}): @debug: {m.Message}");
                    break;
            }
        }

        if (exitCode != 0 && !Log.HasLoggedErrors)
        {
            var text = stderr.Trim();
            Log.LogError(null, "NWCS101", null, null, 0, 0, 0, 0, $"Sass exited with code {exitCode}{(text.Length > 0 ? ": " + text : ".")}");
        }

        if (Log.HasLoggedErrors)
        {
            return false;
        }

        foreach (var (side, css) in pairs)
        {
            if (!File.Exists(css))
            {
                Log.LogError(null, "NWCS101", null, side, 0, 0, 0, 0, $"Sass didn't write '{css}'.");
            }
        }

        return !Log.HasLoggedErrors;
    }

    /// <summary>The fixed options: expanded output (the bundler writes its own), no source map, no <c>@charset</c>, and no stylesheet of the error for a file that fails.</summary>
    internal static List<string> Options(IEnumerable<ITaskItem> loadPaths)
    {
        var options = new List<string> { "--no-source-map", "--no-charset", "--no-error-css", "--no-color", "--no-unicode", "--style=expanded" };
        foreach (var path in loadPaths)
        {
            options.Add("--load-path=" + path.GetMetadata("FullPath"));
        }

        return options;
    }

    internal static string Relative(string path, string directory)
    {
        var root = directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var comparison = Path.DirectorySeparatorChar == '\\' ? System.StringComparison.OrdinalIgnoreCase : System.StringComparison.Ordinal;
        return path.StartsWith(root, comparison) ? path.Substring(root.Length).Replace('\\', '/') : path;
    }

    private (int ExitCode, string Stderr) Run(string fileName, string arguments, string directory)
    {
        var start = new ProcessStartInfo(fileName, arguments)
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        using var process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data != null)
            {
                lock (stdout)
                {
                    stdout.Append(e.Data).Append('\n');
                }
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data != null)
            {
                lock (stderr)
                {
                    stderr.Append(e.Data).Append('\n');
                }
            }
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        if (!process.WaitForExit(Timeout))
        {
            try
            {
                process.Kill();
            }
            catch (System.InvalidOperationException)
            {
            }

            throw new System.TimeoutException($"Sass didn't finish in {Timeout / 1000} seconds.");
        }

        process.WaitForExit();
        foreach (var line in stdout.ToString().Split('\n'))
        {
            if (line.Trim().Length > 0)
            {
                Log.LogMessage(MessageImportance.Low, line);
            }
        }

        return (process.ExitCode, stderr.ToString());
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace NetWasm.UI.Contrib;

/// <summary>
/// Runs the bundled component stylesheet through Lightning CSS for the browsers in <see cref="Browsers"/>: lowers
/// modern syntax they lack (nesting, modern colours, ...), adds vendor prefixes, and minifies when asked. Run by
/// build/NetWasm.UI.Contrib.Styles.Targets.targets; see docs/browser-targets.md.
/// </summary>
public sealed class LightningCss : Task
{
    /// <summary>The bundled stylesheet (NetWasmUIContribStylesBundleFile).</summary>
    [Required]
    public string InputFile { get; set; } = string.Empty;

    /// <summary>The stylesheet to write (NetWasmUIContribStylesFile), only when it changes.</summary>
    [Required]
    public string OutputFile { get; set; } = string.Empty;

    /// <summary>A browserslist query; empty leaves the syntax as it is (prefixes and minifying still apply).</summary>
    public string Browsers { get; set; } = string.Empty;

    public bool Minify { get; set; }

    /// <summary>A lightningcss binary to use instead of the pinned one (not checked).</summary>
    public string Executable { get; set; } = string.Empty;

    /// <summary>Where the pinned binary is cached; a version folder is added.</summary>
    public string CacheDirectory { get; set; } = string.Empty;

    /// <summary>Used when <see cref="CacheDirectory"/> can't be written (a read-only package folder).</summary>
    public string FallbackCacheDirectory { get; set; } = string.Empty;

    public string Registry { get; set; } = LightningCssRelease.DefaultRegistry;

    /// <summary>Side stylesheet paths in the bundle are relative to it.</summary>
    [Required]
    public string ProjectDirectory { get; set; } = string.Empty;

    /// <summary>Errors without a stylesheet location (the browsers query) are reported on it.</summary>
    public string ProjectFile { get; set; } = string.Empty;

    public int TimeoutSeconds { get; set; } = 120;

    public override bool Execute()
    {
        var bundle = File.ReadAllText(InputFile);
        if (bundle.Trim().Length == 0)
        {
            WriteIfChanged(OutputFile, bundle);
            return true;
        }

        string executable;
        try
        {
            executable = Resolve();
        }
        catch (LightningCssException ex)
        {
            Log.LogError(null, ex.Code, null, ProjectFile, 0, 0, 0, 0, ex.Message);
            return false;
        }

        var temporary = OutputFile + ".tmp";
        var arguments = Arguments(Browsers, Minify, InputFile, temporary);
        Log.LogMessage(MessageImportance.Low, "{0} {1}", executable, arguments);

        var (exitCode, output) = Run(executable, arguments, TimeoutSeconds * 1000);
        if (exitCode != 0 || !File.Exists(temporary))
        {
            Delete(temporary);
            var d = exitCode == -1
                ? new TargetsDiagnostic("NWCS105", output, ProjectFile)
                : LightningCssErrors.Map(output, InputFile, bundle, ProjectDirectory, ProjectFile, Browsers);
            Log.LogError(null, d.Code, null, d.File, d.Line, d.Column, 0, 0, d.Message);
            return false;
        }

        var css = File.ReadAllText(temporary);
        Delete(temporary);
        WriteIfChanged(OutputFile, css);
        return true;
    }

    private string Resolve()
    {
        if (Executable.Length > 0)
        {
            if (!File.Exists(Executable))
            {
                throw new LightningCssException("NWCS103", $"NetWasmUIContribStylesLightningCss is '{Executable}', which doesn't exist.");
            }

            return Executable;
        }

        var build = LightningCssRelease.ForThisMachine()
            ?? throw new LightningCssException(
                "NWCS103",
                $"Lightning CSS has no build for this machine ({System.Runtime.InteropServices.RuntimeInformation.OSDescription}, {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}). Set NetWasmUIContribStylesLightningCss to a lightningcss binary.");

        void Log(string message) => this.Log.LogMessage(MessageImportance.High, message);
        var primary = Path.Combine(CacheDirectory, LightningCssRelease.Version);
        try
        {
            return LightningCssInstaller.Install(build, primary, Registry, LightningCssInstaller.HttpDownload, Log);
        }
        catch (Exception ex) when ((ex is UnauthorizedAccessException || ex is IOException) && FallbackCacheDirectory.Length > 0)
        {
            this.Log.LogMessage(MessageImportance.Low, "{0} can't be written ({1}); using {2}.", primary, ex.Message, FallbackCacheDirectory);
            return LightningCssInstaller.Install(build, Path.Combine(FallbackCacheDirectory, LightningCssRelease.Version), Registry, LightningCssInstaller.HttpDownload, Log);
        }
    }

    /// <summary>The command line: <c>--targets "&lt;query&gt;" [--minify] -o &lt;output&gt; &lt;input&gt;</c>.</summary>
    internal static string Arguments(string browsers, bool minify, string input, string output)
    {
        var args = new List<string>();
        if (browsers.Trim().Length > 0)
        {
            args.Add("--targets");
            args.Add(browsers.Trim());
        }

        if (minify)
        {
            args.Add("--minify");
        }

        args.Add("-o");
        args.Add(output);
        args.Add(input);
        var b = new StringBuilder();
        foreach (var arg in args)
        {
            if (b.Length > 0)
            {
                b.Append(' ');
            }

            b.Append(Quote(arg));
        }

        return b.ToString();
    }

    /// <summary>One argument as the C runtime (Windows) and .NET (elsewhere) split a command line.</summary>
    internal static string Quote(string arg)
    {
        if (arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '\t', '"', '\'' }) < 0)
        {
            return arg;
        }

        var b = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var c in arg)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }

            if (c == '"')
            {
                b.Append('\\', backslashes * 2 + 1);
            }
            else
            {
                b.Append('\\', backslashes);
            }

            backslashes = 0;
            b.Append(c);
        }

        b.Append('\\', backslashes * 2);
        return b.Append('"').ToString();
    }

    /// <summary>Runs the binary; the exit code and its stderr and stdout. -1 when it can't be started or times out.</summary>
    internal static (int ExitCode, string Output) Run(string executable, string arguments, int timeoutMilliseconds)
    {
        var info = new ProcessStartInfo(executable, arguments)
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
            StandardErrorEncoding = Encoding.UTF8,
            StandardOutputEncoding = Encoding.UTF8,
        };
        var output = new StringBuilder();
        try
        {
            using var process = new Process { StartInfo = info };
            process.OutputDataReceived += (_, e) => { if (e.Data != null) { lock (output) { output.AppendLine(e.Data); } } };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) { lock (output) { output.AppendLine(e.Data); } } };
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            if (!process.WaitForExit(timeoutMilliseconds))
            {
                try
                {
                    process.Kill();
                }
                catch (InvalidOperationException)
                {
                }

                return (-1, $"Lightning CSS ({executable}) didn't finish in {timeoutMilliseconds / 1000} seconds.");
            }

            process.WaitForExit();
            lock (output)
            {
                return (process.ExitCode, output.ToString());
            }
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            return (-1, $"Lightning CSS ({executable}) can't be started: {ex.Message}");
        }
    }

    internal static void WriteIfChanged(string path, string text)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (File.Exists(path) && File.ReadAllText(path) == text)
        {
            // Unchanged: newer than its inputs, so the step is skipped next time, but the content is the same.
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            return;
        }

        File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
    }
}

using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace NetWasm.UI.Contrib;

/// <summary>A failure to get Dart Sass, with its diagnostic code (NWCS203 to NWCS205).</summary>
internal sealed class SassSetupException : System.Exception
{
    public SassSetupException(string code, string message, System.Exception? inner = null)
        : base(message, inner)
    {
        Code = code;
    }

    public string Code { get; }
}

/// <summary>One standalone Dart Sass archive: its platform (<c>linux-x64-musl</c>), file name and SHA-256.</summary>
internal sealed class SassArchive
{
    public SassArchive(string platform, string file, string sha256)
    {
        Platform = platform;
        File = file;
        Sha256 = sha256;
    }

    public string Platform { get; }
    public string File { get; }
    public string Sha256 { get; }
}

/// <summary>
/// The standalone Dart Sass for this machine: its platform, and the download, check and unpacking of the archive into
/// a cache folder, once per Sass version and platform.
/// </summary>
internal static class DartSass
{
    /// <summary>The platform as Dart Sass names its archives (<c>windows-x64</c>, <c>linux-arm64-musl</c>), or null.</summary>
    public static string? CurrentPlatform()
    {
        string os;
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            os = "windows";
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            os = "macos";
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            os = "linux";
        }
        else
        {
            return null;
        }

        // ToString, so architectures newer than netstandard2.0's enum (RiscV64) still get their name.
        var arch = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant();
        var platform = os + "-" + arch;
        if (os == "linux" && IsMusl())
        {
            platform += "-musl";
        }

        return platform;
    }

    private static bool IsMusl()
    {
        try
        {
            return Directory.Exists("/lib") && Directory.GetFiles("/lib", "ld-musl-*").Length > 0;
        }
        catch (System.Exception)
        {
            return false;
        }
    }

    /// <summary>The archive for <paramref name="platform"/>, or NWCS205.</summary>
    public static SassArchive Select(IEnumerable<SassArchive> archives, string? platform)
    {
        foreach (var archive in archives)
        {
            if (string.Equals(archive.Platform, platform, System.StringComparison.OrdinalIgnoreCase))
            {
                return archive;
            }
        }

        throw new SassSetupException(
            "NWCS205",
            $"Dart Sass has no standalone build for this machine ({platform ?? RuntimeInformation.OSDescription}). Install Sass and set NetWasmUIContribStylesSassExecutable to it, or set NetWasmUIContribStylesSass to false for the built-in SCSS subset.");
    }

    /// <summary>The Dart runtime and Sass snapshot of an unpacked Dart Sass in <paramref name="folder"/>.</summary>
    public static (string Dart, string Snapshot) Files(string folder)
    {
        var src = Path.Combine(Path.Combine(folder, "dart-sass"), "src");
        var dart = Path.Combine(src, RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "dart.exe" : "dart");
        return (dart, Path.Combine(src, "sass.snapshot"));
    }

    /// <summary>
    /// The folder with Dart Sass for <paramref name="archive"/>, in
    /// <c><paramref name="cacheDirectory"/>/&lt;version&gt;/&lt;platform&gt;</c>: there already, or downloaded from
    /// <paramref name="downloadUrl"/>, checked and unpacked.
    /// </summary>
    public static string Acquire(SassArchive archive, string version, string cacheDirectory, string downloadUrl, System.Action<string> log)
    {
        var folder = Path.GetFullPath(Path.Combine(Path.Combine(cacheDirectory, version), archive.Platform));
        var (dart, snapshot) = Files(folder);
        if (File.Exists(dart) && File.Exists(snapshot))
        {
            return folder;
        }

        var url = downloadUrl.TrimEnd('/') + "/" + version + "/" + archive.File;
        var temp = folder + ".tmp-" + System.Guid.NewGuid().ToString("N").Substring(0, 8);
        try
        {
            Directory.CreateDirectory(temp);
            var download = Path.Combine(temp, archive.File);
            log($"Downloading Dart Sass {version} ({archive.Platform}) from {url}");
            Download(url, download);
            Install(download, archive, Path.Combine(temp, "x"));

            // Moved into place in one step: a parallel build sees the whole folder or none. If one got there first, use it.
            try
            {
                Directory.Move(Path.Combine(temp, "x"), folder);
            }
            catch (IOException) when (File.Exists(dart) && File.Exists(snapshot))
            {
            }

            if (!File.Exists(dart) || !File.Exists(snapshot))
            {
                throw new SassSetupException("NWCS203", $"The Dart Sass archive '{archive.File}' doesn't have dart-sass/src/{Path.GetFileName(dart)} and dart-sass/src/sass.snapshot.");
            }

            return folder;
        }
        finally
        {
            try
            {
                if (Directory.Exists(temp))
                {
                    Directory.Delete(temp, recursive: true);
                }
            }
            catch (System.Exception)
            {
                // A leftover temporary folder is harmless.
            }
        }
    }

    /// <summary>Checks <paramref name="file"/> against the archive's SHA-256 (NWCS204), then unpacks it into <paramref name="destination"/>.</summary>
    internal static void Install(string file, SassArchive archive, string destination)
    {
        var actual = Sha256(file);
        if (!string.Equals(actual, archive.Sha256, System.StringComparison.OrdinalIgnoreCase))
        {
            throw new SassSetupException(
                "NWCS204",
                $"The download of '{archive.File}' has SHA-256 {actual}, but this package expects {archive.Sha256.ToLowerInvariant()}. Nothing was unpacked. If NetWasmUIContribStylesSassDownloadUrl points to a mirror, check that it serves the official release.");
        }

        using var stream = File.OpenRead(file);
        if (archive.File.EndsWith(".zip", System.StringComparison.OrdinalIgnoreCase))
        {
            ExtractZip(stream, destination);
            return;
        }

        foreach (var executable in TarGz.Extract(stream, destination))
        {
            MakeExecutable(executable);
        }
    }

    internal static string Sha256(string file)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(file);
        var hash = sha.ComputeHash(stream);
        var hex = new System.Text.StringBuilder(hash.Length * 2);
        foreach (var b in hash)
        {
            hex.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
        }

        return hex.ToString();
    }

    private static void Download(string url, string file)
    {
        try
        {
            using var client = new HttpClient { Timeout = System.TimeSpan.FromMinutes(5) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("NetWasm.UI.Contrib.Styles.Sass");
            using var response = client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
            if (!response.IsSuccessStatusCode)
            {
                throw new SassSetupException("NWCS203", DownloadFailed(url, $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}"));
            }

            using var body = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
            using var output = File.Create(file);
            body.CopyTo(output);
        }
        catch (System.Exception ex) when (ex is HttpRequestException || ex is System.Threading.Tasks.TaskCanceledException || ex is IOException)
        {
            throw new SassSetupException("NWCS203", DownloadFailed(url, ex.GetBaseException().Message), ex);
        }
    }

    private static string DownloadFailed(string url, string reason) =>
        $"Couldn't download Dart Sass from {url}: {reason}. Without network access, install Sass and set NetWasmUIContribStylesSassExecutable to it; for a mirror of the releases, set NetWasmUIContribStylesSassDownloadUrl.";

    private static void ExtractZip(Stream stream, string destination)
    {
        var root = Path.GetFullPath(destination);
        Directory.CreateDirectory(root);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        foreach (var entry in zip.Entries)
        {
            var path = TarGz.Target(root, entry.FullName);
            if (entry.FullName.EndsWith("/", System.StringComparison.Ordinal) || entry.FullName.EndsWith("\\", System.StringComparison.Ordinal))
            {
                Directory.CreateDirectory(path);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var from = entry.Open();
            using var to = File.Create(path);
            from.CopyTo(to);
        }
    }

    private static void MakeExecutable(string path)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return;
        }

        var start = new ProcessStartInfo("chmod", "755 " + CommandLine.Quote(path)) { UseShellExecute = false, CreateNoWindow = true };
        using var chmod = Process.Start(start)!;
        chmod.WaitForExit();
        if (chmod.ExitCode != 0)
        {
            throw new SassSetupException("NWCS203", $"Couldn't make '{path}' executable (chmod exited with {chmod.ExitCode}).");
        }
    }
}

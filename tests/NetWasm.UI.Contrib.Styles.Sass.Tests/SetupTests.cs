using System.Formats.Tar;
using System.IO.Compression;
using System.Xml.Linq;
using NetWasm.UI.Contrib;

namespace NetWasm.UI.Contrib.Styles.Sass.Tests;

/// <summary>The pinned archives, the SHA-256 check and unpacking: no network, no Dart Sass.</summary>
public class SetupTests
{
    internal static string BuildFile(string name) => Path.Combine(AppContext.BaseDirectory, "build", name);

    /// <summary>The pinned version, from the package's props.</summary>
    internal static string Version() =>
        XDocument.Load(BuildFile("NetWasm.UI.Contrib.Styles.Sass.props")).Descendants("NetWasmUIContribStylesSassVersion").Single().Value;

    /// <summary>The archive table, from the package's targets.</summary>
    internal static List<SassArchive> Archives() =>
        XDocument.Load(BuildFile("NetWasm.UI.Contrib.Styles.Sass.targets")).Descendants("_NetWasmUIContribStylesSassArchive")
            .Select(e => new SassArchive((string)e.Attribute("Include")!, (string)e.Attribute("File")!, (string)e.Attribute("Sha256")!))
            .ToList();

    private static string TempDir() => Directory.CreateTempSubdirectory("nwcs-sass-").FullName;

    [Fact]
    public void Every_archive_is_the_pinned_version_with_a_sha256()
    {
        var version = Version();
        Assert.Matches(@"^\d+\.\d+\.\d+$", version);
        var archives = Archives();
        Assert.Equal(12, archives.Count);
        Assert.Equal(archives.Count, archives.Select(a => a.Platform).Distinct().Count());
        foreach (var a in archives)
        {
            Assert.Equal($"dart-sass-{version}-{a.Platform}{(a.Platform.StartsWith("windows", StringComparison.Ordinal) ? ".zip" : ".tar.gz")}", a.File);
            Assert.Matches("^[0-9a-f]{64}$", a.Sha256);
        }

        // The targets' comment names the same version.
        Assert.Contains($"Dart Sass {version}'s", File.ReadAllText(BuildFile("NetWasm.UI.Contrib.Styles.Sass.targets")));
    }

    [Fact]
    public void This_machine_has_an_archive()
    {
        var platform = DartSass.CurrentPlatform();
        Assert.NotNull(platform);
        Assert.Equal(platform, DartSass.Select(Archives(), platform).Platform);
    }

    [Fact]
    public void An_unknown_platform_is_NWCS205()
    {
        var ex = Assert.Throws<SassSetupException>(() => DartSass.Select(Archives(), "plan9-mips"));
        Assert.Equal("NWCS205", ex.Code);
        Assert.Contains("NetWasmUIContribStylesSassExecutable", ex.Message);
    }

    [Fact]
    public void A_tar_gz_is_unpacked_with_its_executable_files()
    {
        var dir = TempDir();
        try
        {
            var longName = "dart-sass/" + new string('d', 120) + "/file.txt";
            var archive = TarGzOf(
                (new PaxTarEntry(TarEntryType.Directory, "dart-sass/src/"), null),
                (new PaxTarEntry(TarEntryType.RegularFile, "dart-sass/src/dart") { Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute }, "runtime"),
                (new PaxTarEntry(TarEntryType.RegularFile, "dart-sass/src/sass.snapshot") { Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite }, "snapshot"),
                (new PaxTarEntry(TarEntryType.RegularFile, longName), "long"),
                (new GnuTarEntry(TarEntryType.RegularFile, "dart-sass/" + new string('g', 120) + ".txt"), "gnu"));

            var executables = TarGz.Extract(new MemoryStream(archive), dir);

            Assert.Equal("runtime", File.ReadAllText(Path.Combine(dir, "dart-sass", "src", "dart")));
            Assert.Equal("snapshot", File.ReadAllText(Path.Combine(dir, "dart-sass", "src", "sass.snapshot")));
            Assert.Equal("long", File.ReadAllText(Path.Combine(dir, longName)));
            Assert.Equal("gnu", File.ReadAllText(Path.Combine(dir, "dart-sass", new string('g', 120) + ".txt")));
            Assert.Equal(new[] { Path.Combine(dir, "dart-sass", "src", "dart") }, executables);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("dart-sass/../../evil.txt")]
    [InlineData("/etc/evil.txt")]
    public void Nothing_is_unpacked_outside_its_folder(string name)
    {
        var dir = TempDir();
        try
        {
            var archive = TarGzOf((new PaxTarEntry(TarEntryType.RegularFile, name), "x"));
            Assert.Throws<InvalidDataException>(() => TarGz.Extract(new MemoryStream(archive), Path.Combine(dir, "x")));
            Assert.False(File.Exists(Path.Combine(dir, "evil.txt")));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void A_zip_is_unpacked_after_its_sha256_is_checked()
    {
        var dir = TempDir();
        try
        {
            var file = Path.Combine(dir, "dart-sass-1.0.0-windows-x64.zip");
            using (var zip = ZipFile.Open(file, ZipArchiveMode.Create))
            {
                using var w = new StreamWriter(zip.CreateEntry("dart-sass/src/sass.snapshot").Open());
                w.Write("snapshot");
            }

            var archive = new SassArchive("windows-x64", Path.GetFileName(file), DartSass.Sha256(file).ToUpperInvariant());
            DartSass.Install(file, archive, Path.Combine(dir, "x"));
            Assert.Equal("snapshot", File.ReadAllText(Path.Combine(dir, "x", "dart-sass", "src", "sass.snapshot")));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void A_wrong_sha256_is_NWCS204_and_nothing_is_unpacked()
    {
        var dir = TempDir();
        try
        {
            var file = Path.Combine(dir, "dart-sass-1.0.0-linux-x64.tar.gz");
            File.WriteAllBytes(file, TarGzOf((new PaxTarEntry(TarEntryType.RegularFile, "dart-sass/src/dart"), "x")));
            var archive = new SassArchive("linux-x64", Path.GetFileName(file), new string('0', 64));

            var ex = Assert.Throws<SassSetupException>(() => DartSass.Install(file, archive, Path.Combine(dir, "x")));
            Assert.Equal("NWCS204", ex.Code);
            Assert.Contains(DartSass.Sha256(file), ex.Message);
            Assert.False(Directory.Exists(Path.Combine(dir, "x")));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void A_cached_copy_is_used_without_a_download()
    {
        var dir = TempDir();
        try
        {
            var archive = new SassArchive("linux-x64", "dart-sass-9.9.9-linux-x64.tar.gz", new string('0', 64));
            var folder = Path.Combine(dir, "9.9.9", "linux-x64");
            var (dart, snapshot) = DartSass.Files(folder);
            Directory.CreateDirectory(Path.GetDirectoryName(dart)!);
            File.WriteAllText(dart, "");
            File.WriteAllText(snapshot, "");

            // The URL can't be reached: a download would fail.
            var log = new List<string>();
            Assert.Equal(Path.GetFullPath(folder), DartSass.Acquire(archive, "9.9.9", dir, "http://127.0.0.1:9/none", log.Add));
            Assert.Empty(log);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void A_failed_download_is_NWCS203_and_leaves_nothing_behind()
    {
        var dir = TempDir();
        try
        {
            var archive = new SassArchive("linux-x64", "dart-sass-9.9.9-linux-x64.tar.gz", new string('0', 64));
            var ex = Assert.Throws<SassSetupException>(() => DartSass.Acquire(archive, "9.9.9", dir, "http://127.0.0.1:9/none", _ => { }));
            Assert.Equal("NWCS203", ex.Code);
            Assert.Contains("http://127.0.0.1:9/none/9.9.9/dart-sass-9.9.9-linux-x64.tar.gz", ex.Message);
            Assert.Contains("NetWasmUIContribStylesSassExecutable", ex.Message);
            Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(dir, "9.9.9")));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData("a", "a")]
    [InlineData("a b", "\"a b\"")]
    [InlineData("", "\"\"")]
    [InlineData(@"C:\a b\", "\"C:\\a b\\\\\"")]
    [InlineData("say \"hi\"", "\"say \\\"hi\\\"\"")]
    [InlineData(@"x\""y", "\"x\\\\\\\"y\"")]
    public void Arguments_are_quoted_for_ProcessStartInfo(string argument, string expected)
    {
        Assert.Equal(expected, CommandLine.Quote(argument));
    }

    [Fact]
    public void Paths_inside_the_project_are_passed_relative()
    {
        var dir = Path.Combine(Path.GetPathRoot(Environment.CurrentDirectory)!, "p");
        Assert.Equal("Pages/Panel.nwui.scss", CompileSass.Relative(Path.Combine(dir, "Pages", "Panel.nwui.scss"), dir));
        var outside = Path.Combine(Path.GetPathRoot(Environment.CurrentDirectory)!, "q", "x.scss");
        Assert.Equal(outside, CompileSass.Relative(outside, dir));
    }

    private static byte[] TarGzOf(params (TarEntry Entry, string? Text)[] entries)
    {
        var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
        using (var tar = new TarWriter(gzip, leaveOpen: true))
        {
            foreach (var (entry, text) in entries)
            {
                if (text != null)
                {
                    entry.DataStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text));
                }

                tar.WriteEntry(entry);
            }
        }

        return output.ToArray();
    }
}

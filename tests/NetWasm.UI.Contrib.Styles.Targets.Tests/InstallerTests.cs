using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using NetWasm.UI.Contrib;

namespace NetWasm.UI.Contrib.Styles.Targets.Tests;

/// <summary>The pinned release, platform choice, tarball reading and the download checks, without the network.</summary>
public class InstallerTests
{
    [Theory]
    [InlineData("windows", Architecture.X64, false, "win32-x64-msvc")]
    [InlineData("windows", Architecture.Arm64, false, "win32-arm64-msvc")]
    [InlineData("osx", Architecture.X64, false, "darwin-x64")]
    [InlineData("osx", Architecture.Arm64, false, "darwin-arm64")]
    [InlineData("linux", Architecture.X64, false, "linux-x64-gnu")]
    [InlineData("linux", Architecture.X64, true, "linux-x64-musl")]
    [InlineData("linux", Architecture.Arm64, false, "linux-arm64-gnu")]
    [InlineData("linux", Architecture.Arm64, true, "linux-arm64-musl")]
    [InlineData("linux", Architecture.Arm, false, "linux-arm-gnueabihf")]
    [InlineData("freebsd", Architecture.X64, false, "freebsd-x64")]
    [InlineData("linux", Architecture.Arm, true, null)]
    [InlineData("windows", Architecture.X86, false, null)]
    [InlineData("other", Architecture.X64, false, null)]
    public void Each_os_and_cpu_gets_its_npm_build(string os, Architecture arch, bool musl, string? expected)
    {
        var platform = LightningCssRelease.Platform(os, arch, musl);
        Assert.Equal(expected, platform);
        if (platform != null)
        {
            Assert.NotNull(LightningCssRelease.Find(platform));
        }
    }

    [Fact]
    public void This_machine_has_a_build()
    {
        Assert.NotNull(LightningCssRelease.ForThisMachine());
    }

    [Fact]
    public void Every_build_is_pinned_by_two_sha256_hashes()
    {
        Assert.Equal(10, LightningCssRelease.Builds.Count);
        Assert.Equal(10, LightningCssRelease.Builds.Select(b => b.Platform).Distinct().Count());
        foreach (var build in LightningCssRelease.Builds)
        {
            Assert.Matches("^[0-9a-f]{64}$", build.TarballSha256);
            Assert.Matches("^[0-9a-f]{64}$", build.BinarySha256);
            Assert.NotEqual(build.TarballSha256, build.BinarySha256);
        }

        Assert.Equal(20, LightningCssRelease.Builds.SelectMany(b => new[] { b.TarballSha256, b.BinarySha256 }).Distinct().Count());
    }

    [Fact]
    public void Tarballs_come_from_the_registry_by_name_and_version()
    {
        var build = LightningCssRelease.Find("linux-x64-gnu")!;
        Assert.Equal(
            "https://registry.npmjs.org/lightningcss-cli-linux-x64-gnu/-/lightningcss-cli-linux-x64-gnu-" + LightningCssRelease.Version + ".tgz",
            build.TarballUrl("https://registry.npmjs.org/"));
        Assert.Equal(
            "https://mirror.example/npm/lightningcss-cli-linux-x64-gnu/-/lightningcss-cli-linux-x64-gnu-" + LightningCssRelease.Version + ".tgz",
            build.TarballUrl("https://mirror.example/npm"));
        Assert.Equal("lightningcss", build.BinaryName);
        Assert.Equal("lightningcss.exe", LightningCssRelease.Find("win32-arm64-msvc")!.BinaryName);
    }

    [Fact]
    public void A_file_is_read_from_a_tgz()
    {
        var tgz = Tgz(("package/README.md", "readme"), ("package/" + new string('d', 120) + "/x", "long"), ("package/lightningcss", "binary"));
        Assert.Equal("binary", Encoding.UTF8.GetString(LightningCssInstaller.Extract(tgz, "package/lightningcss")!));
        Assert.Equal("long", Encoding.UTF8.GetString(LightningCssInstaller.Extract(tgz, "package/" + new string('d', 120) + "/x")!));
        Assert.Null(LightningCssInstaller.Extract(tgz, "package/lightningcss.exe"));
    }

    [Fact]
    public void A_download_is_checked_unpacked_and_cached()
    {
        var (build, tgz) = FakeBuild("binary");
        using var dir = new TempDir();
        var downloads = 0;
        var path = LightningCssInstaller.Install(build, dir.Path, "https://r.example/", url =>
        {
            downloads++;
            Assert.Equal(build.TarballUrl("https://r.example/"), url);
            return tgz;
        });

        Assert.Equal(Path.Combine(dir.Path, "linux-x64-gnu", "lightningcss"), path);
        Assert.Equal("binary", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute, File.GetUnixFileMode(path));
        }

        // Cached: no second download.
        Assert.Equal(path, LightningCssInstaller.Install(build, dir.Path, "https://r.example/", _ => throw new InvalidOperationException()));
        Assert.Equal(1, downloads);
    }

    [Fact]
    public void A_tarball_with_another_hash_is_not_unpacked()
    {
        var (build, _) = FakeBuild("binary");
        var (_, other) = FakeBuild("something else");
        using var dir = new TempDir();
        var ex = Assert.Throws<LightningCssException>(() => LightningCssInstaller.Install(build, dir.Path, "https://r.example/", _ => other));
        Assert.Equal("NWCS104", ex.Code);
        Assert.Contains("not the pinned Lightning CSS", ex.Message);
        Assert.False(Directory.Exists(Path.Combine(dir.Path, "linux-x64-gnu")));
    }

    [Fact]
    public void A_binary_with_another_hash_is_not_written()
    {
        var tgz = Tgz(("package/lightningcss", "binary"));
        var build = new LightningCssRelease.Build("linux-x64-gnu", LightningCssInstaller.Sha256(tgz), new string('0', 64));
        using var dir = new TempDir();
        var ex = Assert.Throws<LightningCssException>(() => LightningCssInstaller.Install(build, dir.Path, "https://r.example/", _ => tgz));
        Assert.Equal("NWCS104", ex.Code);
        Assert.False(Directory.Exists(Path.Combine(dir.Path, "linux-x64-gnu")));
    }

    [Fact]
    public void A_changed_cached_binary_is_not_used()
    {
        var (build, tgz) = FakeBuild("binary");
        using var dir = new TempDir();
        var path = LightningCssInstaller.Install(build, dir.Path, "https://r.example/", _ => tgz);
        File.WriteAllText(path, "changed");
        var ex = Assert.Throws<LightningCssException>(() => LightningCssInstaller.Install(build, dir.Path, "https://r.example/", _ => tgz));
        Assert.Equal("NWCS104", ex.Code);
        Assert.Contains("Delete it", ex.Message);
    }

    [Fact]
    public void A_failed_download_says_how_to_get_it_another_way()
    {
        var (build, _) = FakeBuild("binary");
        using var dir = new TempDir();
        var ex = Assert.Throws<LightningCssException>(() => LightningCssInstaller.Install(build, dir.Path, "https://r.example/", _ => throw new HttpRequestException("no route", new IOException("offline"))));
        Assert.Equal("NWCS104", ex.Code);
        Assert.Contains("offline", ex.Message);
        Assert.Contains("NetWasmUIContribStylesLightningCssRegistry", ex.Message);
        Assert.Contains("NetWasmUIContribStylesLightningCss ", ex.Message);
    }

    internal static (LightningCssRelease.Build Build, byte[] Tgz) FakeBuild(string binary)
    {
        var tgz = Tgz(("package/package.json", "{}"), ("package/lightningcss", binary));
        var build = new LightningCssRelease.Build("linux-x64-gnu", LightningCssInstaller.Sha256(tgz), LightningCssInstaller.Sha256(Encoding.UTF8.GetBytes(binary)));
        return (build, tgz);
    }

    /// <summary>A .tgz as npm writes one (ustar), with a GNU long-name entry for names over 100 bytes.</summary>
    internal static byte[] Tgz(params (string Name, string Text)[] files)
    {
        var tar = new MemoryStream();
        foreach (var (name, text) in files)
        {
            var data = Encoding.UTF8.GetBytes(text);
            if (name.Length > 100)
            {
                var longName = Encoding.UTF8.GetBytes(name + "\0");
                WriteEntry(tar, "././@LongLink", 'L', longName);
            }

            WriteEntry(tar, name.Length > 100 ? name.Substring(0, 100) : name, '0', data);
        }

        tar.Write(new byte[1024]);
        var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(tar.ToArray());
        }

        return output.ToArray();
    }

    private static void WriteEntry(Stream tar, string name, char type, byte[] data)
    {
        var header = new byte[512];
        Encoding.ASCII.GetBytes(name).CopyTo(header, 0);
        Encoding.ASCII.GetBytes("0000644\0").CopyTo(header, 100);
        Encoding.ASCII.GetBytes(Convert.ToString(data.Length, 8).PadLeft(11, '0') + "\0").CopyTo(header, 124);
        header[156] = (byte)type;
        Encoding.ASCII.GetBytes("ustar\0").CopyTo(header, 257);
        Encoding.ASCII.GetBytes("00").CopyTo(header, 263);
        tar.Write(header);
        tar.Write(data);
        tar.Write(new byte[(512 - (data.Length % 512)) % 512]);
    }
}

internal sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nwcs-targets-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

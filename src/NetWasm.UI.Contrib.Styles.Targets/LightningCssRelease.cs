using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace NetWasm.UI.Contrib;

/// <summary>
/// The Lightning CSS release this package uses: the official command-line builds, one npm package per platform
/// (<c>lightningcss-cli-win32-x64-msvc</c> and so on). Each is pinned twice: the SHA-256 of the npm tarball, checked
/// before it is unpacked, and of the binary in it, checked before every run. To move to a newer release, change
/// <see cref="Version"/> and the hashes together (see docs/browser-targets.md, "Updating Lightning CSS").
/// </summary>
internal static class LightningCssRelease
{
    public const string Version = "1.33.0";

    /// <summary>The npm registry; a mirror of it can be set with <c>NetWasmUIContribStylesLightningCssRegistry</c>.</summary>
    public const string DefaultRegistry = "https://registry.npmjs.org/";

    internal sealed class Build
    {
        public Build(string platform, string tarballSha256, string binarySha256)
        {
            Platform = platform;
            TarballSha256 = tarballSha256;
            BinarySha256 = binarySha256;
        }

        /// <summary>The npm package's suffix, as in <c>lightningcss-cli-&lt;Platform&gt;</c>.</summary>
        public string Platform { get; }

        public string TarballSha256 { get; }

        public string BinarySha256 { get; }

        public string Package => "lightningcss-cli-" + Platform;

        public string BinaryName => Platform.StartsWith("win32-", System.StringComparison.Ordinal) ? "lightningcss.exe" : "lightningcss";

        /// <summary><c>&lt;registry&gt;lightningcss-cli-linux-x64-gnu/-/lightningcss-cli-linux-x64-gnu-1.33.0.tgz</c></summary>
        public string TarballUrl(string registry) =>
            registry.TrimEnd('/') + "/" + Package + "/-/" + Package + "-" + Version + ".tgz";
    }

    public static readonly IReadOnlyList<Build> Builds = new[]
    {
        new Build("win32-x64-msvc", "42e66f02e43eb79fca7af83fd1e971b2b3d43e53597d13c97090ecc637c9ea41", "be3ed8a564eea2cf8e8d0a92d807834ef00380b6889566b35ef2c68ff6426b34"),
        new Build("win32-arm64-msvc", "9cb797ed9e381bcd8785c2ca4e6c842143dfe62499355e30459e562dd1f7d9ea", "9fac85064fd278747fd2be09853c78db334f494d474a5f39ea573475f29cab10"),
        new Build("linux-x64-gnu", "17b565d76c88103460916be8b45cdfc87dbec611daaa180ad9f75c8a356c4b31", "e7175508098a87b4e9788a695e9a4d780db727f317f69c1c452d6d0db1fc9817"),
        new Build("linux-x64-musl", "a17fdeaded87c94a3cf90411838b6272035e4543a4c8419d8455a5252e5ec22a", "9cb1dbb5f6fb7de048f11f9e652bdc555e55383f9ed7818d9e7b7aa8750a133c"),
        new Build("linux-arm64-gnu", "61920f7db022e3a5daf4720fad8a453275124f6ce6a1e68dae142cf0ba317a3c", "aad374206d8e64991cccb94e12e01951df7370814bcbe4bd6dee74fa52282500"),
        new Build("linux-arm64-musl", "1807d4f42a7ed7fed653a6d5dfe6c6fb15bef748db0240657095b1a0caf8b1b3", "30e53916abf7fb7c19fe0634a86bb2530cf772a0ed674ad8a53751dbbac50c0a"),
        new Build("linux-arm-gnueabihf", "f13552e59ccbcfffa32a943408a70b27ac02feffa22909f9d6a671b83da8787f", "15d8e027d216b410065b8dc9de2727d8fe35df58b11f3a5dc51ca1d86343cfc6"),
        new Build("darwin-x64", "0e2674a0537c2f9758d402a2d36252578c63bf20979e00c6011938e3bcbab535", "348fd8afa8dc5c29a060f0dd85c78af1dc4ba4d9e5eeff3d1a8af9a992de6dc6"),
        new Build("darwin-arm64", "eea2b02663df0315b2a802e1ee90e13255df2c259c26d3a3136a3b3fbad2505d", "c6a00cbd56610472494060d6b53b74ffd19442c6979b9346667e9abadd2c6c45"),
        new Build("freebsd-x64", "707caf196e0d16cf69c2a266c7c0fec603453da5c49119d740dc93bad104b70e", "c78fa7ace3e05bbe322b61882c886e3e228b7836bf4c725f76056e6762448d22"),
    };

    public static Build? Find(string? platform)
    {
        foreach (var build in Builds)
        {
            if (build.Platform == platform)
            {
                return build;
            }
        }

        return null;
    }

    /// <summary>The build for the machine running the build, or null when there is none.</summary>
    public static Build? ForThisMachine() => Find(Platform(CurrentOs(), RuntimeInformation.OSArchitecture, IsMusl()));

    /// <summary>The npm platform name, as Lightning CSS's own install script picks it; null when unsupported.</summary>
    internal static string? Platform(string os, Architecture arch, bool musl)
    {
        var cpu = arch switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            Architecture.Arm => "arm",
            _ => null,
        };
        return (os, cpu) switch
        {
            ("windows", "x64") => "win32-x64-msvc",
            ("windows", "arm64") => "win32-arm64-msvc",
            ("osx", "x64") => "darwin-x64",
            ("osx", "arm64") => "darwin-arm64",
            ("linux", "x64") => musl ? "linux-x64-musl" : "linux-x64-gnu",
            ("linux", "arm64") => musl ? "linux-arm64-musl" : "linux-arm64-gnu",
            ("linux", "arm") => musl ? null : "linux-arm-gnueabihf",
            ("freebsd", "x64") => "freebsd-x64",
            _ => null,
        };
    }

    private static string CurrentOs()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return "windows";
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            return "osx";
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            return "linux";
        }

        return RuntimeInformation.IsOSPlatform(OSPlatform.Create("FREEBSD")) ? "freebsd" : "other";
    }

    /// <summary>Alpine and other musl distributions have the musl loader in /lib.</summary>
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
}

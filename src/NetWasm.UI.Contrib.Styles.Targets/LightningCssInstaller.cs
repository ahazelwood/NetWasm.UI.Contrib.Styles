using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace NetWasm.UI.Contrib;

/// <summary>A failure to get the Lightning CSS binary, with the diagnostic code to report it under.</summary>
internal sealed class LightningCssException : Exception
{
    public LightningCssException(string code, string message, Exception? inner = null)
        : base(message, inner)
    {
        Code = code;
    }

    public string Code { get; }
}

/// <summary>
/// Gets the pinned Lightning CSS binary for one platform into a cache folder: downloads the npm tarball, checks its
/// SHA-256, unpacks the binary, checks the binary's SHA-256, and makes it executable. The binary is checked again
/// each time it is used, so a changed file in the cache is never run.
/// </summary>
internal static class LightningCssInstaller
{
    /// <summary>The cached binary of <paramref name="build"/>, downloading it first when it isn't there.</summary>
    /// <param name="cacheDirectory">The folder for this release, e.g. <c>…/lightningcss/1.33.0/</c>.</param>
    /// <param name="download">Fetches a URL (replaceable for tests).</param>
    public static string Install(LightningCssRelease.Build build, string cacheDirectory, string registry, Func<string, byte[]> download, Action<string>? log = null)
    {
        var directory = Path.Combine(cacheDirectory, build.Platform);
        var binary = Path.Combine(directory, build.BinaryName);
        if (File.Exists(binary))
        {
            Verify(binary, build);
            return binary;
        }

        var url = build.TarballUrl(registry);
        log?.Invoke($"Downloading Lightning CSS {LightningCssRelease.Version} ({build.Package}) from {url}");
        byte[] tarball;
        try
        {
            tarball = download(url);
        }
        catch (Exception ex) when (ex is not LightningCssException)
        {
            throw new LightningCssException(
                "NWCS104",
                $"Lightning CSS {LightningCssRelease.Version} could not be downloaded from {url}: {Inner(ex)}. Set NetWasmUIContribStylesLightningCssRegistry to an npm registry mirror you can reach, or NetWasmUIContribStylesLightningCss to a lightningcss binary.",
                ex);
        }

        var tarballHash = Sha256(tarball);
        if (tarballHash != build.TarballSha256)
        {
            throw new LightningCssException(
                "NWCS104",
                $"{url} is not the pinned Lightning CSS {LightningCssRelease.Version}: its SHA-256 is {tarballHash}, expected {build.TarballSha256}. Nothing was unpacked.");
        }

        var bytes = Extract(tarball, "package/" + build.BinaryName)
            ?? throw new LightningCssException("NWCS104", $"{url} has no package/{build.BinaryName}.");
        var binaryHash = Sha256(bytes);
        if (binaryHash != build.BinarySha256)
        {
            throw new LightningCssException(
                "NWCS104",
                $"package/{build.BinaryName} in {url} has the SHA-256 {binaryHash}, expected {build.BinarySha256}.");
        }

        // Written under a temporary name and moved into place, so a parallel build never sees half a file.
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, build.BinaryName + "." + Guid.NewGuid().ToString("N") + ".tmp");
        File.WriteAllBytes(temporary, bytes);
        MakeExecutable(temporary);
        try
        {
            File.Move(temporary, binary);
        }
        catch (IOException) when (File.Exists(binary))
        {
            // Another build got there first.
            File.Delete(temporary);
        }

        Verify(binary, build);
        return binary;
    }

    /// <summary>Throws NWCS104 unless the file has the pinned SHA-256.</summary>
    public static void Verify(string binary, LightningCssRelease.Build build)
    {
        string hash;
        using (var stream = File.OpenRead(binary))
        using (var sha = SHA256.Create())
        {
            hash = Hex(sha.ComputeHash(stream));
        }

        if (hash != build.BinarySha256)
        {
            throw new LightningCssException(
                "NWCS104",
                $"{binary} is not the pinned Lightning CSS {LightningCssRelease.Version} ({build.Platform}): its SHA-256 is {hash}, expected {build.BinarySha256}. Delete it to download it again.");
        }
    }

    public static byte[] HttpDownload(string url)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("NetWasm.UI.Contrib.Styles.Targets");
        Exception? last = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                using var response = client.GetAsync(url).GetAwaiter().GetResult();
                if ((int)response.StatusCode == 404)
                {
                    throw new HttpRequestException("404 Not Found");
                }

                response.EnsureSuccessStatusCode();
                return response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is System.Threading.Tasks.TaskCanceledException)
            {
                last = ex;
                if (ex.Message.StartsWith("404", StringComparison.Ordinal))
                {
                    break;
                }

                System.Threading.Thread.Sleep(1000 * (attempt + 1));
            }
        }

        throw last!;
    }

    /// <summary>One file from a .tgz (a gzip-compressed tar), or null when it isn't in it.</summary>
    internal static byte[]? Extract(byte[] tgz, string name)
    {
        using var gzip = new GZipStream(new MemoryStream(tgz), CompressionMode.Decompress);
        var header = new byte[512];
        string? longName = null;
        while (ReadFully(gzip, header))
        {
            if (Array.TrueForAll(header, b => b == 0))
            {
                return null;
            }

            var entryName = longName ?? Field(header, 0, 100);
            longName = null;
            // ustar keeps the start of a long path in a prefix field.
            var prefix = Encoding.ASCII.GetString(header, 257, 5) == "ustar" ? Field(header, 345, 155) : string.Empty;
            if (prefix.Length > 0)
            {
                entryName = prefix + "/" + entryName;
            }

            var size = Octal(header, 124, 12);
            var type = (char)header[156];
            var content = new byte[size];
            if (!ReadFully(gzip, content))
            {
                return null;
            }

            Skip(gzip, (512 - (size % 512)) % 512);
            if (type == 'L')
            {
                // A GNU long name: the next entry's name.
                longName = Encoding.UTF8.GetString(content).TrimEnd('\0');
                continue;
            }

            if ((type == '0' || type == '\0') && entryName == name)
            {
                return content;
            }
        }

        return null;
    }

    private static string Field(byte[] header, int offset, int length)
    {
        var end = offset;
        while (end < offset + length && header[end] != 0)
        {
            end++;
        }

        return Encoding.UTF8.GetString(header, offset, end - offset);
    }

    private static int Octal(byte[] header, int offset, int length)
    {
        // Octal digits, possibly after spaces, ended by a space or NUL.
        var value = 0;
        var i = offset;
        while (i < offset + length && header[i] == (byte)' ')
        {
            i++;
        }

        for (; i < offset + length && header[i] >= (byte)'0' && header[i] <= (byte)'7'; i++)
        {
            value = checked(value * 8 + (header[i] - '0'));
        }

        return value;
    }

    private static bool ReadFully(Stream stream, byte[] buffer)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = stream.Read(buffer, read, buffer.Length - read);
            if (n == 0)
            {
                return false;
            }

            read += n;
        }

        return true;
    }

    private static void Skip(Stream stream, int count)
    {
        if (count > 0)
        {
            ReadFully(stream, new byte[count]);
        }
    }

    internal static string Sha256(byte[] bytes)
    {
        using var sha = SHA256.Create();
        return Hex(sha.ComputeHash(bytes));
    }

    private static string Hex(byte[] hash)
    {
        var b = new StringBuilder(hash.Length * 2);
        foreach (var x in hash)
        {
            b.Append(x.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
        }

        return b.ToString();
    }

    private static string Inner(Exception ex)
    {
        while (ex.InnerException != null)
        {
            ex = ex.InnerException;
        }

        return ex.Message;
    }

    /// <summary>
    /// rwxr-xr-x on Linux and macOS (npm's tarballs don't keep the mode). Through File.SetUnixFileMode (.NET 7+, the
    /// runtime of <c>dotnet build</c>), found by reflection because this assembly targets netstandard2.0.
    /// </summary>
    internal static void MakeExecutable(string path)
    {
        if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows))
        {
            return;
        }

        var modeType = Type.GetType("System.IO.UnixFileMode");
        var set = modeType == null ? null : typeof(File).GetMethod("SetUnixFileMode", new[] { typeof(string), modeType });
        if (set == null)
        {
            throw new LightningCssException("NWCS104", $"{path} can't be made executable on this runtime (needs .NET 7 or later).");
        }

        try
        {
            set.Invoke(null, new[] { path, Enum.ToObject(modeType!, 0x1ED) }); // 0755
        }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException != null)
        {
            throw new LightningCssException("NWCS104", $"{path} can't be made executable: {ex.InnerException.Message}", ex.InnerException);
        }
    }
}

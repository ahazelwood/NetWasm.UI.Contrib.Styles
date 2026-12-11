using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace NetWasm.UI.Contrib;

/// <summary>
/// Unpacks a <c>.tar.gz</c> (ustar, with GNU long names and pax paths): regular files and folders only, and nothing
/// outside the destination. netstandard2.0 has no tar reader, and Dart Sass ships its Linux and macOS builds as tar.gz.
/// </summary>
internal static class TarGz
{
    /// <summary>Unpacks <paramref name="archive"/> into <paramref name="destination"/>.</summary>
    /// <returns>The files whose mode has an executable bit, for <c>chmod</c>.</returns>
    public static List<string> Extract(Stream archive, string destination)
    {
        var root = Path.GetFullPath(destination);
        Directory.CreateDirectory(root);
        var executables = new List<string>();
        var header = new byte[512];
        string? nextName = null;
        using var tar = new GZipStream(archive, CompressionMode.Decompress);
        while (ReadExactly(tar, header, header.Length))
        {
            if (IsZero(header))
            {
                break;
            }

            var name = Text(header, 0, 100);
            if (Text(header, 257, 5) == "ustar")
            {
                var prefix = Text(header, 345, 155);
                if (prefix.Length > 0)
                {
                    name = prefix + "/" + name;
                }
            }

            var size = Octal(header, 124, 12);
            var mode = Octal(header, 100, 8);
            var type = (char)header[156];
            if (nextName != null && type != 'L' && type != 'x')
            {
                name = nextName;
                nextName = null;
            }

            switch (type)
            {
                case 'L':
                    // GNU long name: the data is the next entry's name.
                    nextName = Encoding.UTF8.GetString(ReadData(tar, size)).TrimEnd('\0');
                    continue;
                case 'x':
                    // pax extended header: "<length> path=<name>\n" records for the next entry.
                    nextName = PaxPath(Encoding.UTF8.GetString(ReadData(tar, size))) ?? nextName;
                    continue;
                case '5':
                    Directory.CreateDirectory(Target(root, name));
                    Skip(tar, size);
                    continue;
                case '0':
                case '\0':
                case '7':
                    var path = Target(root, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    using (var file = File.Create(path))
                    {
                        Copy(tar, file, size);
                    }

                    SkipPadding(tar, size);
                    if ((mode & 0x49) != 0)
                    {
                        executables.Add(path);
                    }

                    continue;
                default:
                    // Links, devices, global pax headers: Dart Sass's archives have none that matter.
                    Skip(tar, size);
                    continue;
            }
        }

        return executables;
    }

    /// <summary>The full path for an entry, which must be inside <paramref name="root"/>.</summary>
    internal static string Target(string root, string name)
    {
        var relative = name.Replace('\\', '/');
        if (relative.StartsWith("/", System.StringComparison.Ordinal) || Path.IsPathRooted(relative))
        {
            throw new InvalidDataException($"The archive has an absolute path: '{name}'.");
        }

        var top = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var full = Path.GetFullPath(Path.Combine(top, relative)).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (full != top && !full.StartsWith(top + Path.DirectorySeparatorChar, System.StringComparison.Ordinal))
        {
            throw new InvalidDataException($"The archive has a path outside its folder: '{name}'.");
        }

        return full;
    }

    /// <summary>The <c>path</c> record of a pax header: records are <c>"&lt;length&gt; key=value\n"</c>.</summary>
    internal static string? PaxPath(string records)
    {
        string? path = null;
        var at = 0;
        while (at < records.Length)
        {
            var space = records.IndexOf(' ', at);
            if (space < 0 || !int.TryParse(records.Substring(at, space - at), out var length) || length <= space - at + 1 || at + length > records.Length)
            {
                break;
            }

            var record = records.Substring(space + 1, at + length - space - 2);
            if (record.StartsWith("path=", System.StringComparison.Ordinal))
            {
                path = record.Substring(5);
            }

            at += length;
        }

        return path;
    }

    private static string Text(byte[] header, int offset, int length)
    {
        var end = offset;
        while (end < offset + length && header[end] != 0)
        {
            end++;
        }

        return Encoding.UTF8.GetString(header, offset, end - offset);
    }

    private static long Octal(byte[] header, int offset, int length)
    {
        long value = 0;
        for (var i = offset; i < offset + length; i++)
        {
            var b = header[i];
            if (b == 0 || b == (byte)' ')
            {
                if (value != 0)
                {
                    break;
                }

                continue;
            }

            if (b < (byte)'0' || b > (byte)'7')
            {
                throw new InvalidDataException("The archive has a malformed header.");
            }

            value = (value * 8) + (b - '0');
        }

        return value;
    }

    private static bool IsZero(byte[] block)
    {
        foreach (var b in block)
        {
            if (b != 0)
            {
                return false;
            }
        }

        return true;
    }

    private static byte[] ReadData(Stream s, long size)
    {
        var data = new byte[size];
        if (!ReadExactly(s, data, (int)size))
        {
            throw new InvalidDataException("The archive ends early.");
        }

        SkipPadding(s, size);
        return data;
    }

    private static void Copy(Stream from, Stream to, long size)
    {
        var buffer = new byte[81920];
        while (size > 0)
        {
            var n = from.Read(buffer, 0, (int)System.Math.Min(buffer.Length, size));
            if (n <= 0)
            {
                throw new InvalidDataException("The archive ends early.");
            }

            to.Write(buffer, 0, n);
            size -= n;
        }
    }

    private static void Skip(Stream s, long size)
    {
        Copy(s, Stream.Null, size);
        SkipPadding(s, size);
    }

    private static void SkipPadding(Stream s, long size)
    {
        var padding = (512 - (size % 512)) % 512;
        Copy(s, Stream.Null, padding);
    }

    private static bool ReadExactly(Stream s, byte[] buffer, int count)
    {
        var read = 0;
        while (read < count)
        {
            var n = s.Read(buffer, read, count - read);
            if (n <= 0)
            {
                if (read == 0)
                {
                    return false;
                }

                throw new InvalidDataException("The archive ends early.");
            }

            read += n;
        }

        return true;
    }
}

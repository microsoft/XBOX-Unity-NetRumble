using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace UnityBuild.Infrastructure;

internal static class Hashing
{
    public static string Sha1OfFile(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexString(SHA1.HashData(stream)).ToLowerInvariant();
    }

    public static string Sha256OfFile(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    public static string Sha256OfText(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }

    /// <summary>Hashes a set of files as "relative/path TAB file-sha256" lines in ordinal order, joined with LF.</summary>
    public static string Sha256OfFileSet(string root, IEnumerable<string> relativePaths)
    {
        var lines = new List<string>();
        foreach (string relative in relativePaths)
        {
            string full = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            lines.Add(relative + "\t" + Sha256OfFile(full));
        }
        lines.Sort(StringComparer.Ordinal);
        return Sha256OfText(string.Join("\n", lines));
    }
}

using System;
using System.IO;
using System.Security.Cryptography;

namespace IlScan.Config;

/// <summary>File hashes for reports.</summary>
public static class FileHashes
{
    /// <summary>The SHA-256 of the file's bytes, as upper-case hexadecimal.</summary>
    public static string Sha256(string path)
    {
        try
        {
            return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ScanException($"Cannot hash {path}: {ex.Message}");
        }
    }
}

using System;
using System.Collections.Generic;

namespace UnityBuild.Infrastructure;

/// <summary>A file by its full path, with the SHA-256 of its bytes as lowercase hexadecimal.</summary>
internal sealed record HashedFile(string Path, string Sha256);

/// <summary>Hashes files for the build results. One build run hashes each path once, however many profiles name it.</summary>
internal sealed class FileHashCache
{
    private readonly Dictionary<string, string> _hashes = new(StringComparer.Ordinal);

    public HashedFile Hash(string fullPath)
    {
        if (!_hashes.TryGetValue(fullPath, out string? sha256))
        {
            sha256 = Hashing.Sha256OfFile(fullPath);
            _hashes[fullPath] = sha256;
        }
        return new HashedFile(fullPath, sha256);
    }
}

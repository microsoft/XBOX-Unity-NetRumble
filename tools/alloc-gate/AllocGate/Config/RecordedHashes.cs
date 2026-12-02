using System;
using System.Collections.Generic;
using IlScan;
using IlScan.Config;

namespace AllocGate.Config;

/// <summary>
/// Checks files against the SHA-256 that a build result records, before any analysis. It hashes each distinct file once
/// per gate run, so a file that the result names twice, such as a PlayFab adapter DLL that another PlayFab adapter assembly
/// references, costs one hash.
/// </summary>
internal sealed class RecordedHashes
{
    private readonly string _resultPath;
    private readonly Dictionary<string, string> _actual = new(StringComparer.OrdinalIgnoreCase);

    public RecordedHashes(string resultPath)
    {
        _resultPath = resultPath;
    }

    /// <summary>The number of distinct files checked.</summary>
    public int Count => _actual.Count;

    /// <summary>Stops the gate with exit code 2 unless the file exists and has the recorded SHA-256.</summary>
    public void Require(string file, string recorded)
    {
        if (!_actual.TryGetValue(file, out string? actual))
        {
            actual = Hash(file);
            _actual.Add(file, actual);
        }

        if (!string.Equals(actual, recorded, StringComparison.OrdinalIgnoreCase))
        {
            throw BindingErrors.Mismatch($"{file} changed after the build: its SHA-256 is {actual}, but {_resultPath} records {recorded}.");
        }
    }

    /// <summary>The SHA-256 of a file that <see cref="Require"/> checked, as upper-case hexadecimal.</summary>
    public string Sha256Of(string file) => _actual[file];

    private string Hash(string file)
    {
        try
        {
            return FileHashes.Sha256(file);
        }
        catch (ScanException ex)
        {
            throw BindingErrors.Mismatch($"{ex.Message} {_resultPath} names that file.");
        }
    }
}

using System;
using System.Collections.Generic;

namespace IlScan.Debugging;

/// <summary>
/// Compiler facts the C# compiler records in the portable PDB: the CompilationOptions and
/// CompilationMetadataReferences custom debug information of the module.
/// </summary>
public sealed record CompilationInfo(
    IReadOnlyDictionary<string, string> Options,
    IReadOnlyList<MetadataReferenceInfo> References)
{
    public string Option(string key) => Options.TryGetValue(key, out string? value) ? value : string.Empty;
}

/// <summary>One compile-time reference as recorded in the PDB.</summary>
public sealed record MetadataReferenceInfo(
    string FileName,
    string Aliases,
    bool EmbedInteropTypes,
    uint TimeStamp,
    uint ImageSize,
    Guid Mvid);

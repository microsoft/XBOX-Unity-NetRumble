using System.Collections.Generic;
using IlScan.Metadata;

namespace AllocGate.Config;

/// <summary>A DLL that the gate scans, with the SHA-256 of its bytes.</summary>
internal sealed record ScannedDll(string Name, string Path, string Sha256);

/// <summary>
/// Every file that the analysis reads: the scanned DLLs (each with its portable PDB), the references and the class
/// library. With a build result, the result names each of them, and <see cref="BoundFiles"/> counts the distinct files
/// whose SHA-256 the gate checked against it. Without one, the configuration and the command line name them.
/// </summary>
internal sealed record AnalysisFiles(
    IReadOnlyList<ScannedDll> Scanned,
    IReadOnlyList<string> References,
    ClassLibraryFiles ClassLibrary,
    string? BuildResultPath,
    IReadOnlyList<UnbuiltAssembly> UnbuiltAssemblies,
    int? BoundFiles);

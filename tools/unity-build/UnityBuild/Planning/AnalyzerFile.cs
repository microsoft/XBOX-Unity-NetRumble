using System;
using System.IO;
using UnityBuild.Infrastructure;

namespace UnityBuild.Planning;

internal enum AnalyzerFileKind
{
    /// <summary>A Roslyn analyzer DLL. The compiler gets it with -a:.</summary>
    Analyzer,

    /// <summary>A global analyzer configuration file. The compiler gets it with -analyzerconfig:.</summary>
    Configuration,
}

/// <summary>A file that the PlayFab adapter assemblies compile with, and its SHA-256 for the report.</summary>
internal sealed record AnalyzerFile(AnalyzerFileKind Kind, string Path, string Sha256)
{
    /// <summary>The compiler option, exactly as the response file holds it.</summary>
    public string CompilerOption => (Kind == AnalyzerFileKind.Analyzer ? "-a:\"" : "-analyzerconfig:\"") + Path + "\"";
    /// <summary>Reads the file once to hash it. A missing file stops the build.</summary>
    public static AnalyzerFile Read(AnalyzerFileKind kind, string path)
    {
        string fullPath = System.IO.Path.GetFullPath(path);
        try
        {
            return new AnalyzerFile(kind, fullPath, Hashing.Sha256OfFile(fullPath));
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            string what = kind == AnalyzerFileKind.Analyzer ? "analyzer DLL" : "analyzer configuration";
            throw new BuildConfigurationException($"The {what} {fullPath} does not exist.", e);
        }
    }
}

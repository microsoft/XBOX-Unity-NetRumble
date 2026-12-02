using System;
using System.Collections.Generic;
using UnityBuild.Assets;

namespace UnityBuild.Assemblies;

/// <summary>
/// Where an assembly definition or a plug-in comes from: a resolved package, a sample in a package's "samples" list, or
/// the project's Assets folder. For a sample, <see cref="Name"/> is the name of its package.
/// </summary>
internal sealed record AssetOrigin(string Name, string Version, bool IsImmutable, bool IsTestable, bool IsSample = false);

internal sealed class AssemblyDefinition
{
    private static readonly string[] CodeGenSuffixes = { ".CodeGen", ".Compiler", ".CodeGen.Tests", ".Compiler.Tests", ".Compiler.Client" };
    private static readonly string[] StrictCodeGenSuffixes = { ".CodeGen", ".Compiler" };
    private const string UnityPrefix = "Unity.";

    private readonly List<string> _sourceFiles = new();
    private readonly List<string> _problems = new();

    public AssemblyDefinition(AsmdefData data, string asmdefPath, string directory, AssetOrigin origin, string? guid)
    {
        Data = data;
        AsmdefPath = asmdefPath;
        Directory = directory;
        Origin = origin;
        Guid = guid;
    }

    public AsmdefData Data { get; }

    public string Name => Data.Name;

    public string AsmdefPath { get; }

    public string Directory { get; }

    public AssetOrigin Origin { get; }

    public string? Guid { get; }

    /// <summary>Full paths in ordinal order once the catalog is complete.</summary>
    public IReadOnlyList<string> SourceFiles => _sourceFiles;

    /// <summary>Setup problems that Unity reports as errors for this assembly.</summary>
    public IReadOnlyList<string> Problems => _problems;

    public void AddSourceFile(string path)
    {
        _sourceFiles.Add(path);
    }

    public void AddProblem(string problem)
    {
        _problems.Add(problem);
    }

    public void SortSourceFiles()
    {
        _sourceFiles.Sort(StringComparer.Ordinal);
    }

    /// <summary>
    /// IL post-processor assemblies, as UnityEditor.Scripting.ScriptCompilation.UnityCodeGenHelpers and
    /// CompilationPipelineCommonHelper name them. Unity adds Unity.CompilationPipeline.Common.dll to their references.
    /// </summary>
    public bool NeedsCompilationPipelineCommon => HasUnityPrefixAndSuffix(CodeGenSuffixes);

    /// <summary>UnityCodeGenHelpers.IsCodeGen: "Unity.*.CodeGen" and "Unity.*.Compiler", ignoring case.</summary>
    public bool IsCodeGen => HasUnityPrefixAndSuffix(StrictCodeGenSuffixes);

    private bool HasUnityPrefixAndSuffix(string[] suffixes)
    {
        if (!Name.StartsWith(UnityPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        foreach (string suffix in suffixes)
        {
            if (Name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }
}

internal sealed class PrecompiledPlugin
{
    public PrecompiledPlugin(string fileName, string fullPath, AssetOrigin origin, bool isManaged, PluginImporterSettings settings)
    {
        FileName = fileName;
        FullPath = fullPath;
        Origin = origin;
        IsManaged = isManaged;
        Settings = settings;
    }

    public string FileName { get; }

    public string FullPath { get; }

    public AssetOrigin Origin { get; }

    public bool IsManaged { get; }

    public PluginImporterSettings Settings { get; }
}

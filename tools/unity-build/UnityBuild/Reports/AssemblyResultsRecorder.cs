using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityBuild.Compilation;
using UnityBuild.Infrastructure;
using UnityBuild.Profiles;

namespace UnityBuild.Reports;

/// <summary>
/// Makes the assembly results of each profile (assemblies.json). Besides each assembly's status, they name every file that
/// the allocation gate reads, with its SHA-256: the compiled DLLs and PDBs, the references of each compiled PlayFab adapter
/// assembly, and the profile's class library. One recorder serves one build run, so it hashes each file once.
/// </summary>
internal sealed class AssemblyResultsRecorder
{
    private const string AssemblyFilePattern = "*.dll";

    private readonly string _tool;
    private readonly KitAssemblies _kit;
    private readonly FileHashCache _hashes = new();

    public AssemblyResultsRecorder(string tool, KitAssemblies kit)
    {
        _tool = tool;
        _kit = kit;
    }

    /// <param name="classLibraryFolder">The full path of the profile's class library, or null for a profile without one.</param>
    public ProfileAssemblyResults Record(ReportProfile profile, IReadOnlyList<CompileResult> results, string binFolder, string? classLibraryFolder)
    {
        Dictionary<string, IReadOnlyList<HashedFile>> references = results
            .Where(result => result.Outcome == AssemblyOutcome.Compiled && _kit.Contains(result.Assembly.Name))
            .ToDictionary(result => result.Assembly.Name, result => (IReadOnlyList<HashedFile>)result.References.Select(_hashes.Hash).ToList(), StringComparer.Ordinal);
        return new ProfileAssemblyResults(
            ProfileAssemblyResults.CurrentSchemaVersion,
            _tool,
            profile.Name,
            _kit.NamePrefix,
            binFolder,
            classLibraryFolder is null ? null : ClassLibrary(classLibraryFolder),
            profile.Assemblies.Select(a => new AssemblyResult(a.Name, a.PlayFabAdapter, a.Status, a.Reason, a.DllSha256, a.PdbSha256, references.GetValueOrDefault(a.Name))).ToList());
    }

    /// <summary>Every DLL in the folder and its subfolders, by path. The gate indexes them as it indexes the folder itself.</summary>
    private RecordedClassLibrary ClassLibrary(string folder)
    {
        List<string> files;
        try
        {
            files = Directory.EnumerateFiles(folder, AssemblyFilePattern, SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList();
        }
        catch (DirectoryNotFoundException e)
        {
            throw new BuildConfigurationException($"The class library {folder} of profiles.json does not exist in the Unity install.", e);
        }
        if (files.Count == 0)
        {
            throw new BuildConfigurationException($"The class library {folder} of profiles.json has no DLLs.");
        }
        return new RecordedClassLibrary(folder, files.Select(_hashes.Hash).ToList());
    }
}

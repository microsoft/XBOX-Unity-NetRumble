using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using IlScan;
using IlScan.Config;
using IlScan.Metadata;

namespace AllocGate.Config;

/// <summary>The assembly results of one profile of the Editorless build: &lt;output&gt;/&lt;profile&gt;/assemblies.json of tools/unity-build.</summary>
internal sealed record BuildResultFile(
    int SchemaVersion,
    string? Tool,
    string? Profile,
    string? PlayFabAdapterAssemblyPrefix,
    string? BinFolder,
    RecordedClassLibrary? ClassLibrary,
    IReadOnlyList<BuildResultAssembly>? Assemblies);

/// <summary>References lists the files of the compile's -r: options. Only a compiled PlayFab adapter assembly has them.</summary>
internal sealed record BuildResultAssembly(string Name, bool PlayFabAdapter, string Status, string? Reason, string? DllSha256, string? PdbSha256, IReadOnlyList<RecordedFile>? References);

/// <summary>The class library of a player profile: its folder and every DLL in the folder and its subfolders.</summary>
internal sealed record RecordedClassLibrary(string? Folder, IReadOnlyList<RecordedFile>? Files);

internal sealed record RecordedFile(string? Path, string? Sha256);

/// <summary>A PlayFab adapter assembly that the build did not compile in the profile, and whether that fails the gate.</summary>
internal sealed record UnbuiltAssembly(string Name, string Status, string Reason, bool FailsGate);

/// <summary>
/// Binds a build result to every assembly and PDB that the gate reads, so that of the build's files the command line
/// gives only the result, the profile and profiles.json. Binding proves these points before any analysis, or it stops
/// the gate with exit code 2:
/// the result comes from tools/unity-build in the expected format, for the profile that the gate checks, with the
/// the PlayFab adapter prefix of profiles.json; the PlayFab adapter flag of each assembly follows that prefix; the PlayFab adapter DLLs
/// that the gate lists in the result's bin folder are exactly the assemblies that the result marks compiled; and each
/// compiled PlayFab adapter DLL and PDB, each reference of their compiles, and each class-library file has the SHA-256 that
/// the build recorded. The gate scans the compiled PlayFab adapter assemblies. It lists a skipped one as not built. One that
/// failed, was not built because a reference failed, or was blocked fails the gate (exit code 1).
/// </summary>
internal static class BuildResult
{
    public const string ExpectedTool = "tools/unity-build";
    public const int ExpectedSchemaVersion = 2;
    private const string Compiled = "compiled";
    private const string Skipped = "skipped";
    private const string DllExtension = ".dll";
    private const string PdbExtension = ".pdb";
    private const string UncPrefix = @"\\";
    private static readonly HashSet<string> Failed = new(StringComparer.Ordinal) { "failed", "not built", "blocked" };
    private static readonly Regex Sha256Text = new(@"^[0-9A-Fa-f]{64}\z", RegexOptions.CultureInvariant);

    public static AnalysisFiles Bind(string path, string profile, BuildProfiles profiles)
    {
        if (!profiles.HasProfile(profile))
        {
            throw new ScanException($"{profiles.Path} has no profile {BindingErrors.Display(profile)}. Give the profile whose build result the gate checks.");
        }

        BuildResultFile file = Read(path);
        RequireIdentity(file, path, profile, profiles);
        IReadOnlyList<BuildResultAssembly> assemblies = RequireWellFormed(file, path, profiles);
        RequireReferences(assemblies, path);
        string binFolder = RequireLocalPath(file.BinFolder, path, "the bin folder");
        RecordedClassLibrary classLibrary = RequireClassLibrary(file.ClassLibrary, path);
        List<BuildResultAssembly> kit = assemblies.Where(assembly => assembly.PlayFabAdapter).ToList();
        List<BuildResultAssembly> compiled = kit.Where(IsCompiled).ToList();
        if (compiled.Count == 0)
        {
            throw new ScanException($"{path}: the build compiled no PlayFab adapter assembly in profile {BindingErrors.Display(profile)}, so the gate has nothing to scan.");
        }

        IReadOnlyDictionary<string, string> dlls = ListBinFolder(binFolder, path);
        RequireSameKitDlls(kit, path, profiles, dlls);
        var hashes = new RecordedHashes(path);
        List<ScannedDll> scanned = compiled.Select(assembly => BindAssembly(assembly, dlls[assembly.Name], hashes)).ToList();
        List<string> references = BindFiles(compiled.SelectMany(assembly => assembly.References!), hashes);
        List<string> classLibraryFiles = BindFiles(classLibrary.Files!, hashes);
        return new AnalysisFiles(scanned, references, ClassLibraryFiles.Listed(classLibrary.Folder!, classLibraryFiles), path, Unbuilt(kit), hashes.Count);
    }

    private static BuildResultFile Read(string path)
    {
        try
        {
            return JsonFiles.LoadStrict<BuildResultFile>(path);
        }
        catch (ScanException ex)
        {
            throw BindingErrors.Mismatch($"{ex.Message} A build attempt deletes the results of every profile before it starts.");
        }
    }

    private static void RequireIdentity(BuildResultFile file, string path, string profile, BuildProfiles profiles)
    {
        if (file.Tool != ExpectedTool || file.SchemaVersion != ExpectedSchemaVersion)
        {
            throw BindingErrors.Mismatch($"{path} comes from {BindingErrors.Display(file.Tool)} in format version {file.SchemaVersion}. "
                + $"The gate reads results of {ExpectedTool} in format version {ExpectedSchemaVersion}.");
        }

        if (file.Profile != profile)
        {
            throw BindingErrors.Mismatch($"{path} describes the profile {BindingErrors.Display(file.Profile)}, but the gate checks the profile {BindingErrors.Display(profile)}.");
        }

        if (file.PlayFabAdapterAssemblyPrefix != profiles.KitPrefix)
        {
            throw BindingErrors.Mismatch($"{path} uses the PlayFab adapter prefix {BindingErrors.Display(file.PlayFabAdapterAssemblyPrefix)}, but {profiles.Path} names {BindingErrors.Display(profiles.KitPrefix)}.");
        }
    }

    private static IReadOnlyList<BuildResultAssembly> RequireWellFormed(BuildResultFile file, string path, BuildProfiles profiles)
    {
        IReadOnlyList<BuildResultAssembly> assemblies = file.Assemblies ?? throw BindingErrors.Mismatch($"{path} lists no assemblies.");
        if (assemblies.Any(assembly => assembly is null || string.IsNullOrWhiteSpace(assembly.Name) || string.IsNullOrWhiteSpace(assembly.Status)))
        {
            throw BindingErrors.Mismatch($"{path}: every assembly needs a name and a status.");
        }

        string? unknown = assemblies.Select(assembly => assembly.Status).FirstOrDefault(status => status is not (Compiled or Skipped) && !Failed.Contains(status));
        if (unknown is not null)
        {
            throw BindingErrors.Mismatch($"{path}: the status {BindingErrors.Display(unknown)} is unknown. The build writes {Compiled}, {Skipped} or {string.Join(", ", Failed)}.");
        }

        string? duplicate = assemblies.GroupBy(assembly => assembly.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1)?.Key;
        if (duplicate is not null)
        {
            throw BindingErrors.Mismatch($"{path} lists the assembly {BindingErrors.Display(duplicate)} twice.");
        }

        BuildResultAssembly? misflagged = assemblies.FirstOrDefault(assembly => assembly.PlayFabAdapter != profiles.IsKit(assembly.Name));
        if (misflagged is not null)
        {
            throw BindingErrors.Mismatch($"{path} marks {BindingErrors.Display(misflagged.Name)} as {(misflagged.PlayFabAdapter ? string.Empty : "not ")}a PlayFab adapter assembly, "
                + $"but the prefix {BindingErrors.Display(profiles.KitPrefix)} of {profiles.Path} says that it is {(misflagged.PlayFabAdapter ? "not " : string.Empty)}one.");
        }

        BuildResultAssembly? unhashed = assemblies.FirstOrDefault(assembly => IsCompiledKit(assembly) && !(IsSha256(assembly.DllSha256) && IsSha256(assembly.PdbSha256)));
        if (unhashed is not null)
        {
            throw BindingErrors.Mismatch($"{path} records no valid SHA-256 for the DLL or the PDB of {BindingErrors.Display(unhashed.Name)}.");
        }

        return assemblies;
    }

    /// <summary>Each compiled PlayFab adapter assembly lists the references of its compile, and no other assembly lists any.</summary>
    private static void RequireReferences(IReadOnlyList<BuildResultAssembly> assemblies, string path)
    {
        BuildResultAssembly? wrong = assemblies.FirstOrDefault(assembly => IsCompiledKit(assembly) == assembly.References is null);
        if (wrong is not null)
        {
            throw BindingErrors.Mismatch(IsCompiledKit(wrong)
                ? $"{path} records no references for {BindingErrors.Display(wrong.Name)}."
                : $"{path} records references for {BindingErrors.Display(wrong.Name)}, which is not a compiled PlayFab adapter assembly.");
        }

        foreach (BuildResultAssembly assembly in assemblies.Where(IsCompiledKit))
        {
            foreach (RecordedFile reference in assembly.References!)
            {
                RequireRecordedDll(reference, path, $"a reference of {BindingErrors.Display(assembly.Name)}");
            }
        }
    }

    /// <summary>A player profile's result names its class library: a folder and the DLLs in it, each with its SHA-256.</summary>
    private static RecordedClassLibrary RequireClassLibrary(RecordedClassLibrary? classLibrary, string path)
    {
        if (classLibrary is null)
        {
            throw new ScanException($"{path} names no class library. The gate checks player profiles, and profiles.json gives each of them the class library that IL2CPP compiles in.");
        }

        string folder = RequireLocalPath(classLibrary.Folder, path, "the class-library folder");
        if (classLibrary.Files is not { Count: > 0 } files)
        {
            throw BindingErrors.Mismatch($"{path} records no class-library files.");
        }

        string prefix = Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar;
        foreach (RecordedFile file in files)
        {
            RequireRecordedDll(file, path, "a class-library file");
            if (!file.Path!.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                throw BindingErrors.Mismatch($"{path}: the class-library file {BindingErrors.Display(file.Path)} is not in the folder {BindingErrors.Display(folder)}.");
            }
        }

        string? duplicate = files.GroupBy(file => file.Path!, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1)?.Key;
        if (duplicate is not null)
        {
            throw BindingErrors.Mismatch($"{path} lists the class-library file {BindingErrors.Display(duplicate)} twice.");
        }

        RequireSameClassLibraryFiles(folder, files, path);
        return classLibrary;
    }

    /// <summary>
    /// The gate lists the DLLs of the class-library folder itself. They must be exactly the files that the result lists,
    /// so that a file left out of the result cannot make a reference assembly stand in for it.
    /// </summary>
    private static void RequireSameClassLibraryFiles(string folder, IReadOnlyList<RecordedFile> files, string path)
    {
        IReadOnlyList<string> listed;
        try
        {
            listed = ClassLibraryFiles.InFolder(folder).Files;
        }
        catch (ScanException ex)
        {
            throw BindingErrors.Mismatch($"{ex.Message} {path} names it as the class-library folder.");
        }

        var recorded = new HashSet<string>(files.Select(file => file.Path!), StringComparer.OrdinalIgnoreCase);
        string? extra = listed.FirstOrDefault(file => !recorded.Contains(file));
        if (extra is not null)
        {
            throw BindingErrors.Mismatch($"The class-library folder holds {extra}, which {path} does not list.");
        }

        var present = new HashSet<string>(listed, StringComparer.OrdinalIgnoreCase);
        string? missing = recorded.Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault(file => !present.Contains(file));
        if (missing is not null)
        {
            throw BindingErrors.Mismatch($"{path} lists the class-library file {BindingErrors.Display(missing)}, but the folder has no such file.");
        }
    }

    private static void RequireRecordedDll(RecordedFile? file, string path, string what)
    {
        string dll = RequireLocalPath(file?.Path, path, what);
        if (!dll.EndsWith(DllExtension, StringComparison.OrdinalIgnoreCase) || !IsSha256(file!.Sha256))
        {
            throw BindingErrors.Mismatch($"{path}: {what}, {BindingErrors.Display(dll)}, needs a .dll path and a valid SHA-256.");
        }
    }

    /// <summary>A path from the result must be a full, normalized path on a local drive, because the gate reads the file there.</summary>
    private static string RequireLocalPath(string? value, string path, string what)
    {
        if (value is null || value.Contains('\0') || !Path.IsPathFullyQualified(value) || value.StartsWith(UncPrefix, StringComparison.Ordinal) || Path.GetFullPath(value) != value)
        {
            throw BindingErrors.Mismatch($"{path}: {what}, {BindingErrors.Display(value)}, is not a full path on a local drive.");
        }

        return value;
    }

    private static IReadOnlyDictionary<string, string> ListBinFolder(string binFolder, string path)
    {
        try
        {
            return DllFolder.ByAssemblyName(DllFolder.List(binFolder));
        }
        catch (ScanException ex)
        {
            throw BindingErrors.Mismatch($"{ex.Message} {path} names it as the bin folder.");
        }
    }

    /// <summary>
    /// The gate lists the PlayFab adapter DLLs of the bin folder itself, by the prefix of profiles.json. They must be exactly
    /// the assemblies that the result marks compiled: no DLL may be missing from the result or marked as not compiled,
    /// and no compiled assembly may lack its DLL.
    /// </summary>
    private static void RequireSameKitDlls(IReadOnlyList<BuildResultAssembly> kit, string path, BuildProfiles profiles, IReadOnlyDictionary<string, string> dllsInFolder)
    {
        Dictionary<string, BuildResultAssembly> byName = kit.ToDictionary(assembly => assembly.Name, StringComparer.OrdinalIgnoreCase);
        foreach (string name in dllsInFolder.Keys.Where(profiles.IsKit).Order(StringComparer.Ordinal))
        {
            if (!byName.TryGetValue(name, out BuildResultAssembly? assembly))
            {
                throw BindingErrors.Mismatch($"The bin folder holds {name}.dll, a PlayFab adapter assembly that {path} does not list.");
            }

            if (!IsCompiled(assembly))
            {
                throw BindingErrors.Mismatch($"The bin folder holds {name}.dll, but {path} marks that assembly {BindingErrors.Display(assembly.Status)}.");
            }
        }

        string? missing = kit.Where(IsCompiled).Select(assembly => assembly.Name).FirstOrDefault(name => !dllsInFolder.ContainsKey(name));
        if (missing is not null)
        {
            throw BindingErrors.Mismatch($"{path} marks {BindingErrors.Display(missing)} compiled, but the bin folder has no DLL of that name.");
        }
    }

    /// <summary>The DLL and the portable PDB of a compiled PlayFab adapter assembly must have the SHA-256 that the build recorded.</summary>
    private static ScannedDll BindAssembly(BuildResultAssembly assembly, string dll, RecordedHashes hashes)
    {
        hashes.Require(dll, assembly.DllSha256!);
        hashes.Require(Path.ChangeExtension(dll, PdbExtension), assembly.PdbSha256!);
        return new ScannedDll(assembly.Name, dll, hashes.Sha256Of(dll));
    }

    /// <summary>Checks each recorded file against its SHA-256 and returns the distinct paths in their first order.</summary>
    private static List<string> BindFiles(IEnumerable<RecordedFile> files, RecordedHashes hashes)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var paths = new List<string>();
        foreach (RecordedFile file in files)
        {
            hashes.Require(file.Path!, file.Sha256!);
            if (seen.Add(file.Path!))
            {
                paths.Add(file.Path!);
            }
        }

        return paths;
    }

    private static List<UnbuiltAssembly> Unbuilt(IReadOnlyList<BuildResultAssembly> kit) =>
        kit.Where(assembly => !IsCompiled(assembly))
            .Select(assembly => new UnbuiltAssembly(assembly.Name, assembly.Status, assembly.Reason ?? string.Empty, assembly.Status != Skipped))
            .ToList();

    private static bool IsCompiled(BuildResultAssembly assembly) => assembly.Status == Compiled;

    private static bool IsCompiledKit(BuildResultAssembly assembly) => assembly.PlayFabAdapter && IsCompiled(assembly);

    private static bool IsSha256(string? text) => text is not null && Sha256Text.IsMatch(text);
}
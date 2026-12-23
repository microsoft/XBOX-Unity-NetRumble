using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using UnityBuild.Assemblies;
using UnityBuild.Compilation;
using UnityBuild.Infrastructure;
using UnityBuild.Packages;
using UnityBuild.Planning;
using UnityBuild.Profiles;
using UnityBuild.Reports;
using UnityBuild.Unity;
using UnityBuild.Versioning;

namespace UnityBuild;

/// <summary>
/// One build: read the project, resolve and fetch its packages, catalog the assemblies, then plan and compile each profile.
/// </summary>
internal sealed class BuildRun
{
    public const string ToolName = "tools/unity-build";

    // Roslyn compiles one assembly on several threads, so the build starts one compiler for every two logical processors.
    private const int ProcessorsPerCompile = 2;

    // Unity reads extra compiler options from these files in Assets. The build cannot apply them the same way.
    private static readonly string[] ResponseFileNames = { "csc.rsp", "mcs.rsp" };

    // The folder in Assets where the Package Manager imports package samples.
    private const string ImportedSamplesFolder = "Samples";

    private readonly CommandLine _options;
    private readonly TextWriter _log;
    private readonly RetryingFileSystem _fileSystem;

    public BuildRun(CommandLine options, TextWriter log, RetryingFileSystem fileSystem)
    {
        _options = options;
        _log = log;
        _fileSystem = fileSystem;
    }

    public BuildReport Execute(OutputFolder output)
    {
        // Before any step that can fail, so that no older result outlives this attempt.
        output.ForgetAssemblyResults();
        string projectRoot = Path.GetFullPath(_options.ProjectRoot);
        UnityVersion projectVersion = UnityInstallation.ReadProjectVersion(projectRoot);
        UnityInstallation unity = UnityInstallation.Open(_options.UnityDataDir ?? UnityInstallation.DefaultEditorDataDir(projectVersion));
        if (unity.Version != projectVersion)
        {
            if (!_options.AllowOtherEditorVersion)
            {
                throw new BuildConfigurationException($"The project uses Unity {projectVersion}, but the Editor at {unity.EditorDataDir} is {unity.Version}. To build with that Editor, pass -AllowOtherEditorVersion.");
            }
            _log.WriteLine($"The project uses Unity {projectVersion}. The build uses the Editor at {unity.EditorDataDir}, which is {unity.Version}.");
        }
        ProfileSet profiles = ProfileSet.Read(Path.GetFullPath(_options.ProfilesPath), SystemReferences.Known);
        IReadOnlyList<BuildProfile> selected = profiles.Select(_options.Profile);
        IReadOnlyList<AnalyzerFile> kitAnalyzers = ReadAnalyzerFiles(_options);
        string assetsDir = Path.Combine(projectRoot, "Assets");
        RejectResponseFiles(assetsDir);

        OutputRoot cacheRoot = OutputRoot.At(_options.CacheDir);
        string packagesDir = Path.Combine(projectRoot, "Packages");
        ProjectManifest manifest = ProjectManifest.Read(packagesDir);
        BuiltInPackageIndex builtIns = BuiltInPackageIndex.Scan(unity.BuiltInPackagesDir);
        EditorPackageMetadata editorMetadata = EditorPackageMetadata.Read(unity.EditorManifestPath);
        var tarballs = new TarballCache(cacheRoot.Subfolder("pkg"), _fileSystem);
        var gitPackages = new GitPackageCache(cacheRoot.Subfolder("git"), new GitClient(_log), _fileSystem, _log);
        using var registry = new RegistryClient(cacheRoot.Subfolder("registry"), unity.BundledPackagesDir, _fileSystem);

        _log.WriteLine($"Resolving the packages of {manifest.Path}.");
        var source = new ProjectCandidateSource(packagesDir, builtIns, editorMetadata, registry, tarballs, gitPackages);
        PackageResolution resolution = new PackageResolver(source).Resolve(ProjectCandidateSource.MergeEmbedded(packagesDir, manifest.Dependencies), manifest.PinnedPackages);
        var store = new PackageStore(builtIns, registry, tarballs);
        List<ResolvedPackage> packages = resolution.Packages.Select(store.Materialize).ToList();
        _log.WriteLine($"Resolved {packages.Count} packages.");

        selected = SkipProfilesWithoutSamples(selected, packages, _options.Profile, _log);
        HashSet<string> samplePackages = selected.SelectMany(p => p.PackageSamples).ToHashSet(StringComparer.Ordinal);
        AssemblyCatalog catalog = AssemblyCatalog.Build(CatalogRoots(packages, samplePackages, assetsDir, _log));
        _log.WriteLine($"Found {catalog.Assemblies.Count} assembly definitions and {catalog.Plugins.Count} plug-in DLLs.");

        AssemblyPlanner planner = CreatePlanner(unity, profiles, builtIns, packages, catalog, kitAnalyzers);
        var compilerOptions = profiles.CompilerOptions;
        int maxParallelCompiles = Math.Max(1, Environment.ProcessorCount / ProcessorsPerCompile);
        var recorder = new AssemblyResultsRecorder(ToolName, profiles.KitAssemblies);
        var warnings = new WarningPolicy(profiles.KitAssemblies, profiles.WarningRule, projectRoot);
        var profileReports = new List<ReportProfile>();
        foreach (BuildProfile profile in selected)
        {
            ProfilePlan plan = planner.Plan(profile);
            _log.WriteLine($"Profile {profile.Name}: compiling {plan.Planned.Count} assemblies ({plan.Skipped.Count} skipped, {plan.Blocked.Count} blocked).");
            OutputRoot profileDir = output.CleanProfileDir(profile.Name);
            var compiler = new UnityCompiler(unity, compilerOptions, profile, profileDir);
            IReadOnlyList<CompileResult> results = BuildScheduler.Run(plan, compiler, maxParallelCompiles);
            ReportProfile report = ReportBuilder.Profile(plan, results, catalog.Problems, warnings);
            string? classLibrary = profile.ClassLibrary is null ? null : unity.DataSubfolder(profile.ClassLibrary);
            ReportWriter.WriteAssemblyResults(recorder.Record(report, results, compiler.BinFolder, classLibrary), output.AssemblyResultsOf(profile.Name), _fileSystem);
            profileReports.Add(report);
            _log.WriteLine($"Profile {profile.Name}: {(report.Passed ? "pass" : "fail")}. Compiled {report.Counts.Compiled}, failed {report.Counts.Failed}, not built {report.Counts.NotBuilt}, blocked {report.Counts.Blocked}.");
        }

        bool passed = profileReports.All(p => p.Passed);
        return new BuildReport(
            ToolName,
            ReportBuilder.UtcNow(),
            passed ? BuildReport.ResultPass : BuildReport.ResultFail,
            passed ? ExitCodes.Success : ExitCodes.BuildFailed,
            null,
            projectRoot,
            unity.Version.ToString(),
            unity.EditorDataDir,
            CompilerDescription(unity, compilerOptions),
            profiles.Status,
            profiles.Note,
            ReportBuilder.DefineGroups(profiles.AllGroups(unity.Version)),
            profiles.KitAssemblies.NamePrefix,
            profiles.WarningRule.NamePrefixes,
            ReportBuilder.Analyzers(kitAnalyzers),
            packages.Select(ReportBuilder.Package).ToList(),
            resolution.Notes,
            catalog.Problems,
            catalog.Notes,
            profileReports);
    }

    // The analyzer files come from the command line, so the build has no path of another tool in it.
    private static IReadOnlyList<AnalyzerFile> ReadAnalyzerFiles(CommandLine options)
    {
        if (options.AnalyzerConfigs.Count > 0 && options.Analyzers.Count == 0)
        {
            throw new BuildConfigurationException("--analyzer-config needs at least one --analyzer.");
        }
        var files = new List<AnalyzerFile>();
        files.AddRange(options.Analyzers.Select(path => AnalyzerFile.Read(AnalyzerFileKind.Analyzer, path)));
        files.AddRange(options.AnalyzerConfigs.Select(path => AnalyzerFile.Read(AnalyzerFileKind.Configuration, path)));
        return files;
    }

    private static void RejectResponseFiles(string assetsDir)
    {
        foreach (string name in ResponseFileNames)
        {
            string path = Path.Combine(assetsDir, name);
            try
            {
                File.ReadAllText(path);
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
                continue;
            }
            throw new BuildConfigurationException($"{path} adds compiler options in Unity. This build does not apply them. Move the options into asmdef settings or profiles.json.");
        }
    }

    // "all" skips a profile whose sample package the project lacks.
    private static IReadOnlyList<BuildProfile> SkipProfilesWithoutSamples(IReadOnlyList<BuildProfile> selected, IReadOnlyList<ResolvedPackage> packages, string request, TextWriter log)
    {
        if (request != ProfileSet.AllProfiles)
        {
            return selected;
        }
        var kept = new List<BuildProfile>();
        foreach (BuildProfile profile in selected)
        {
            string? missing = profile.PackageSamples.FirstOrDefault(name => packages.All(p => p.Name != name));
            if (missing is null)
            {
                kept.Add(profile);
            }
            else
            {
                log.WriteLine($"Skipping profile {profile.Name}: the project has no package {missing} for its samples.");
            }
        }
        return kept;
    }

    private static List<CatalogRoot> CatalogRoots(IReadOnlyList<ResolvedPackage> packages, IReadOnlyCollection<string> samplePackages, string assetsDir, TextWriter log)
    {
        var roots = packages
            .Select(p => new CatalogRoot(new AssetOrigin(p.Name, p.Version, p.IsImmutable, p.IsTestable), p.Directory, IsAssetsFolder: false))
            .ToList();
        foreach (string name in samplePackages.OrderBy(n => n, StringComparer.Ordinal))
        {
            ResolvedPackage package = packages.FirstOrDefault(p => p.Name == name)
                ?? throw new BuildConfigurationException($"profiles.json compiles the samples of {name}, and the project has no such package.");
            foreach (string sampleDir in SampleFolders(package))
            {
                // An import copies a sample into Assets, so it compiles with the rules of Assets scripts.
                roots.Add(new CatalogRoot(new AssetOrigin(package.Name, package.Version, package.IsImmutable, package.IsTestable, IsSample: true), sampleDir, IsAssetsFolder: true));
            }
        }
        try
        {
            if ((File.GetAttributes(assetsDir) & FileAttributes.Directory) != 0)
            {
                // The Package Manager imports samples into Assets/Samples. They compile from their packages instead, so an
                // imported copy, which can be out of date, never stands in for the package's own files.
                if (Directory.Exists(Path.Combine(assetsDir, ImportedSamplesFolder)))
                {
                    log.WriteLine($"Skipping {Path.Combine(assetsDir, ImportedSamplesFolder)}: the samples compile from their packages.");
                }
                roots.Add(new CatalogRoot(new AssetOrigin("Assets", string.Empty, IsImmutable: false, IsTestable: true), assetsDir, IsAssetsFolder: true, new[] { ImportedSamplesFolder }));
            }
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            // A project without an Assets folder has no project scripts.
        }
        return roots;
    }

    // The "samples" list of package.json names each sample's folder, relative to the package (Unity Manual, "Samples").
    private static IEnumerable<string> SampleFolders(ResolvedPackage package)
    {
        string manifestPath = Path.Combine(package.Directory, "package.json");
        using JsonDocument document = JsonFiles.Read(manifestPath);
        JsonElement root = JsonFiles.RequireObject(document.RootElement, manifestPath);
        if (!root.TryGetProperty("samples", out JsonElement samples) || samples.ValueKind != JsonValueKind.Array || samples.GetArrayLength() == 0)
        {
            throw new BuildConfigurationException($"profiles.json compiles the samples of {package.Name}, and {manifestPath} lists no samples.");
        }
        var folders = new List<string>();
        foreach (JsonElement sample in samples.EnumerateArray())
        {
            string relative = JsonFiles.RequireString(JsonFiles.RequireObject(sample, manifestPath), "path", $"{manifestPath} samples");
            string folder = Path.GetFullPath(Path.Combine(package.Directory, relative));
            if (!Directory.Exists(folder))
            {
                throw new BuildConfigurationException($"{manifestPath} lists the sample folder {relative}, and it does not exist.");
            }
            folders.Add(folder);
        }
        return folders;
    }

    private static AssemblyPlanner CreatePlanner(UnityInstallation unity, ProfileSet profiles, BuiltInPackageIndex builtIns, IReadOnlyList<ResolvedPackage> packages, AssemblyCatalog catalog, IReadOnlyList<AnalyzerFile> kitAnalyzers)
    {
        var resolvedNames = new HashSet<string>(packages.Select(p => p.Name), StringComparer.Ordinal);
        var engineReferences = new EngineReferences(builtIns);
        var engineSets = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        IReadOnlyList<string> EngineSet(BuildProfile profile)
        {
            if (!engineSets.TryGetValue(profile.Name, out IReadOnlyList<string>? set))
            {
                set = engineReferences.For(unity.DataSubfolder(profile.EngineAssemblies), profile.IsEditor, resolvedNames);
                engineSets[profile.Name] = set;
            }
            return set;
        }
        var systemSets = new Dictionary<(string ApiLevel, bool EditorOnly), IReadOnlyList<string>>();
        IReadOnlyList<string> SystemSet(string apiLevel, bool editorOnly)
        {
            if (!systemSets.TryGetValue((apiLevel, editorOnly), out IReadOnlyList<string>? set))
            {
                set = SystemReferences.For(apiLevel, editorOnly, unity);
                systemSets[(apiLevel, editorOnly)] = set;
            }
            return set;
        }

        var versionDefines = new VersionDefineEvaluator(unity.Version, packages.ToDictionary(p => p.Name, p => p.Version, StringComparer.Ordinal));
        return new AssemblyPlanner(profiles, catalog, versionDefines, unity.Version, EngineSet, SystemSet, unity.CompilationPipelineCommonDll, kitAnalyzers);
    }

    private static string CompilerDescription(UnityInstallation unity, CompilerOptionSet options)
    {
        string roslyn = FileVersionInfo.GetVersionInfo(unity.CscDll).ProductVersion ?? "unknown version";
        return $"Roslyn {roslyn} ({unity.CscDll}) run by {unity.DotnetHost}, C# {options.LanguageVersion}";
    }
}

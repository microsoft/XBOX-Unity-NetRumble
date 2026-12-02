using System;
using System.Collections.Generic;
using System.Linq;
using UnityBuild.Assemblies;
using UnityBuild.Profiles;

namespace UnityBuild.Planning;

internal sealed record IgnoredReference(string Reference, string Reason);

internal sealed record SkippedAssembly(AssemblyDefinition Definition, string Reason);

internal sealed record BlockedAssembly(AssemblyDefinition Definition, IReadOnlyList<string> Problems);

internal sealed record DefineSetView(string ApiLevel, IReadOnlyList<DefineEntry> Defines);

/// <summary>An assembly that the profile compiles, with everything the compiler needs.</summary>
internal sealed class PlannedAssembly
{
    public PlannedAssembly(
        AssemblyDefinition definition,
        string apiLevel,
        IReadOnlyList<DefineEntry> defines,
        IReadOnlyList<string> versionDefines,
        IReadOnlyList<PlannedAssembly> assemblyReferences,
        IReadOnlyList<string> precompiledReferences,
        IReadOnlyList<string> engineReferences,
        IReadOnlyList<string> systemReferences,
        IReadOnlyList<IgnoredReference> ignoredReferences,
        IReadOnlyList<string> setupWarnings,
        IReadOnlyList<AnalyzerFile> analyzers,
        bool suppressWarnings,
        bool checksXmlDocumentation)
    {
        Definition = definition;
        ApiLevel = apiLevel;
        Defines = defines;
        VersionDefines = versionDefines;
        AssemblyReferences = assemblyReferences;
        PrecompiledReferences = precompiledReferences;
        EngineReferences = engineReferences;
        SystemReferences = systemReferences;
        IgnoredReferences = ignoredReferences;
        SetupWarnings = setupWarnings;
        Analyzers = analyzers;
        SuppressWarnings = suppressWarnings;
        ChecksXmlDocumentation = checksXmlDocumentation;
    }

    public AssemblyDefinition Definition { get; }

    public string Name => Definition.Name;

    public string ApiLevel { get; }

    /// <summary>Every define on the compiler command line, with the group that supplies it.</summary>
    public IReadOnlyList<DefineEntry> Defines { get; }

    public IReadOnlyList<string> VersionDefines { get; }

    public IReadOnlyList<PlannedAssembly> AssemblyReferences { get; }

    public IReadOnlyList<string> PrecompiledReferences { get; }

    public IReadOnlyList<string> EngineReferences { get; }

    public IReadOnlyList<string> SystemReferences { get; }

    public IReadOnlyList<IgnoredReference> IgnoredReferences { get; }

    public IReadOnlyList<string> SetupWarnings { get; }

    /// <summary>The analyzer DLLs and analyzer configurations that the compiler loads for this assembly. Only the PlayFab adapter assemblies have them.</summary>
    public IReadOnlyList<AnalyzerFile> Analyzers { get; }

    /// <summary>True when the compiler gets -warn:0. See <see cref="AssemblyPlanner"/> for the rule.</summary>
    public bool SuppressWarnings { get; }

    /// <summary>
    /// True when the compiler gets -doc. It then writes the XML documentation file, and it warns about each public type or
    /// member without XML documentation and about malformed XML documentation. Only the PlayFab adapter assemblies get it, because
    /// the PlayFab adapter must document every public type and member, and its API reference comes from that documentation.
    /// </summary>
    public bool ChecksXmlDocumentation { get; }
}

internal sealed class ProfilePlan
{
    public ProfilePlan(BuildProfile profile, IReadOnlyList<PlannedAssembly> planned, IReadOnlyList<SkippedAssembly> skipped, IReadOnlyList<BlockedAssembly> blocked, IReadOnlyList<DefineSetView> defineSets, IReadOnlyList<string> problems)
    {
        Profile = profile;
        Planned = planned;
        Skipped = skipped;
        Blocked = blocked;
        DefineSets = defineSets;
        Problems = problems;
    }

    public BuildProfile Profile { get; }

    /// <summary>In dependency order: an assembly comes after every assembly it references.</summary>
    public IReadOnlyList<PlannedAssembly> Planned { get; }

    public IReadOnlyList<SkippedAssembly> Skipped { get; }

    public IReadOnlyList<BlockedAssembly> Blocked { get; }

    public IReadOnlyList<DefineSetView> DefineSets { get; }

    /// <summary>Problems that fail the whole profile.</summary>
    public IReadOnlyList<string> Problems { get; }
}

/// <summary>
/// Decides, for one profile, which assemblies compile and with what. The compatibility rules follow
/// UnityEditor.dll 6000.3.25f1 (CustomScriptAssembly.IsCompatibleWith, EditorBuildRules.AddScriptAssemblyReferences and GetPrecompiledReferences).
/// </summary>
internal sealed class AssemblyPlanner
{
    public const string VersionDefinesGroup = "versionDefines";
    public const string VersionDefinesSource = "The assembly's own versionDefines (Unity Manual, 'Assembly definition files', 'Define symbols based on Unity and project package versions'), evaluated against the resolved packages and the Unity version.";

    // Unity matches scripts to assemblies, so an assembly definition without scripts never becomes an assembly.
    private const string NoScriptsReason = "It has no scripts. Unity builds no assembly for it, and references to it are ignored.";

    // Unity's own package assemblies that every other custom assembly references without asking
    // (UnityEditor.dll 6000.3.25f1, AutoReferencedPackageAssemblies). Assemblies with noEngineReferences and
    // IL post-processor assemblies do not get them (EditorBuildRules.ToScriptAssemblies).
    private static readonly string[] PlayerAutoReferences = { "UnityEngine.UI" };
    private static readonly string[] EditorAutoReferences = { "UnityEditor.UI", "UnityEngine.UI" };
    private static readonly HashSet<string> NoAutoReferences = new(StringComparer.Ordinal)
    {
        "UnityEngine.UI", "UnityEditor.UI", "UnityEngine.TestRunner", "UnityEditor.TestRunner",
    };

    private readonly ProfileSet _profiles;
    private readonly AssemblyCatalog _catalog;
    private readonly VersionDefineEvaluator _versionDefines;
    private readonly Func<BuildProfile, IReadOnlyList<string>> _engineReferences;
    private readonly Func<string, bool, IReadOnlyList<string>> _systemReferences;
    private readonly string _compilationPipelineCommon;
    private readonly Versioning.UnityVersion _unityVersion;
    private readonly IReadOnlyList<AnalyzerFile> _kitAnalyzers;

    public AssemblyPlanner(
        ProfileSet profiles,
        AssemblyCatalog catalog,
        VersionDefineEvaluator versionDefines,
        Versioning.UnityVersion unityVersion,
        Func<BuildProfile, IReadOnlyList<string>> engineReferences,
        Func<string, bool, IReadOnlyList<string>> systemReferences,
        string compilationPipelineCommon,
        IReadOnlyList<AnalyzerFile> kitAnalyzers)
    {
        _profiles = profiles;
        _catalog = catalog;
        _versionDefines = versionDefines;
        _unityVersion = unityVersion;
        _engineReferences = engineReferences;
        _systemReferences = systemReferences;
        _compilationPipelineCommon = compilationPipelineCommon;
        _kitAnalyzers = kitAnalyzers;
    }

    public ProfilePlan Plan(BuildProfile profile)
    {
        var globals = new Dictionary<string, IReadOnlyList<DefineEntry>>(StringComparer.Ordinal);
        IReadOnlyList<DefineEntry> GlobalsFor(string apiLevel)
        {
            if (!globals.TryGetValue(apiLevel, out IReadOnlyList<DefineEntry>? entries))
            {
                entries = _profiles.GlobalDefines(profile, apiLevel, _unityVersion);
                globals[apiLevel] = entries;
            }
            return entries;
        }

        var drafts = new Dictionary<string, Draft>(StringComparer.Ordinal);
        var skipped = new List<SkippedAssembly>();
        var blocked = new Dictionary<string, BlockedAssembly>(StringComparer.Ordinal);
        foreach (AssemblyDefinition definition in _catalog.Assemblies)
        {
            string apiLevel = profile.ApiLevelFor(definition.Data.IsEditorOnly);
            IReadOnlyList<DefineEntry> global = GlobalsFor(apiLevel);
            VersionDefineResult versionDefines = _versionDefines.Evaluate(definition);
            if (definition.Problems.Count > 0)
            {
                blocked[definition.Name] = new BlockedAssembly(definition, definition.Problems);
                continue;
            }
            string? invalid = DefineConstraints.FirstInvalid(definition.Data.DefineConstraints);
            if (invalid is not null)
            {
                blocked[definition.Name] = new BlockedAssembly(definition, new[] { $"Invalid define constraint: '{invalid}'." });
                continue;
            }
            if (definition.SourceFiles.Count == 0)
            {
                skipped.Add(new SkippedAssembly(definition, NoScriptsReason));
                continue;
            }
            var defineSet = new HashSet<string>(global.Select(entry => entry.Name), StringComparer.Ordinal);
            defineSet.UnionWith(versionDefines.Defines);
            string? skipReason = IncompatibilityReason(definition, profile, defineSet);
            if (skipReason is not null)
            {
                skipped.Add(new SkippedAssembly(definition, skipReason));
                continue;
            }
            drafts[definition.Name] = new Draft(definition, apiLevel, global, versionDefines);
        }

        LinkReferences(drafts, skipped, blocked);
        AddAutoReferences(drafts, blocked, profile.IsEditor ? EditorAutoReferences : PlayerAutoReferences);
        BlockDependentsOfBlocked(drafts, blocked);
        List<Draft> ordered = Order(drafts, blocked);

        var problems = new List<string>();
        Dictionary<string, PrecompiledPlugin> plugins = CompatiblePlugins(profile, GlobalsFor(profile.ApiLevel), problems);
        var planned = new Dictionary<string, PlannedAssembly>(StringComparer.Ordinal);
        foreach (Draft draft in ordered)
        {
            planned[draft.Definition.Name] = Build(draft, profile, plugins, planned);
        }

        var defineSets = new List<DefineSetView> { new(profile.ApiLevel, GlobalsFor(profile.ApiLevel)) };
        if (profile.EditorOnlyApiLevel != profile.ApiLevel)
        {
            defineSets.Add(new DefineSetView(profile.EditorOnlyApiLevel, GlobalsFor(profile.EditorOnlyApiLevel)));
        }
        return new ProfilePlan(
            profile,
            ordered.Select(draft => planned[draft.Definition.Name]).ToList(),
            skipped,
            blocked.Values.OrderBy(b => b.Definition.Name, StringComparer.Ordinal).ToList(),
            defineSets,
            problems);
    }

    private static string? IncompatibilityReason(AssemblyDefinition definition, BuildProfile profile, IReadOnlySet<string> defines)
    {
        if (definition.Origin.IsSample && !profile.PackageSamples.Contains(definition.Origin.Name))
        {
            return $"Sample of {definition.Origin.Name}. Only a profile whose packageSamples names that package compiles it.";
        }
        AsmdefData data = definition.Data;
        bool includeTests = data.DefineConstraints.Contains(AsmdefData.IncludeTestsDefine);
        bool testsFramework = data.DefineConstraints.Contains(AsmdefData.TestsFrameworkDefine);
        if (!profile.IsEditor && (includeTests || testsFramework))
        {
            return "Test assembly. Player builds leave it out unless they include tests.";
        }
        string? unmet = DefineConstraints.FirstUnmet(data.DefineConstraints, defines);
        if (unmet is not null)
        {
            return $"Define constraint '{unmet}' is not met.";
        }
        if (includeTests && !definition.Origin.IsTestable)
        {
            return "Test assembly in a package that is not testable.";
        }
        if (data.IncludePlatforms.Count == 0 && data.ExcludePlatforms.Count == 0)
        {
            return null;
        }
        string platform = profile.IsEditor ? AsmdefData.EditorPlatform : profile.Platform;
        if (data.ExcludePlatforms.Count > 0)
        {
            return data.ExcludePlatforms.Contains(platform) ? $"Platform {platform} is excluded." : null;
        }
        return data.IncludePlatforms.Contains(platform) ? null : $"Platform {platform} is not included ({string.Join(", ", data.IncludePlatforms)}).";
    }

    private void LinkReferences(Dictionary<string, Draft> drafts, List<SkippedAssembly> skipped, Dictionary<string, BlockedAssembly> blocked)
    {
        var skippedByName = skipped.ToDictionary(s => s.Definition.Name, StringComparer.Ordinal);
        foreach (Draft draft in drafts.Values)
        {
            foreach (string reference in draft.Definition.Data.References)
            {
                AssemblyDefinition? target = _catalog.Find(reference);
                if (target is null)
                {
                    draft.Ignored.Add(new IgnoredReference(reference, "No assembly definition has this name or GUID. Unity ignores such references."));
                }
                else if (target == draft.Definition)
                {
                    draft.Ignored.Add(new IgnoredReference(reference, "The assembly references itself."));
                }
                else if (drafts.TryGetValue(target.Name, out Draft? dependency))
                {
                    if (!draft.Dependencies.Contains(dependency))
                    {
                        draft.Dependencies.Add(dependency);
                    }
                }
                else if (blocked.ContainsKey(target.Name))
                {
                    draft.BlockedDependencies.Add(target.Name);
                }
                else if (skippedByName.TryGetValue(target.Name, out SkippedAssembly? skip))
                {
                    draft.Ignored.Add(new IgnoredReference(reference, $"{target.Name} is not built in this profile: {skip.Reason}"));
                }
            }
        }
    }

    private static void AddAutoReferences(Dictionary<string, Draft> drafts, Dictionary<string, BlockedAssembly> blocked, string[] autoReferences)
    {
        foreach (Draft draft in drafts.Values)
        {
            AssemblyDefinition definition = draft.Definition;
            if (definition.Data.NoEngineReferences || definition.IsCodeGen || NoAutoReferences.Contains(definition.Name))
            {
                continue;
            }
            foreach (string name in autoReferences)
            {
                if (drafts.TryGetValue(name, out Draft? target))
                {
                    if (!draft.Dependencies.Contains(target))
                    {
                        draft.Dependencies.Add(target);
                    }
                }
                else if (blocked.ContainsKey(name) && !draft.BlockedDependencies.Contains(name))
                {
                    draft.BlockedDependencies.Add(name);
                }
            }
        }
    }

    private static void BlockDependentsOfBlocked(Dictionary<string, Draft> drafts, Dictionary<string, BlockedAssembly> blocked)
    {
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (Draft draft in drafts.Values.ToList())
            {
                var reasons = draft.BlockedDependencies.Concat(draft.Dependencies.Where(d => blocked.ContainsKey(d.Definition.Name)).Select(d => d.Definition.Name)).Distinct().ToList();
                if (reasons.Count == 0)
                {
                    continue;
                }
                blocked[draft.Definition.Name] = new BlockedAssembly(draft.Definition, reasons.Select(name => $"It references {name}, which cannot build.").ToList());
                drafts.Remove(draft.Definition.Name);
                changed = true;
            }
        }
    }

    // Kahn's algorithm in name order, so the order is the same on every run.
    private static List<Draft> Order(Dictionary<string, Draft> drafts, Dictionary<string, BlockedAssembly> blocked)
    {
        var remaining = new Dictionary<Draft, int>();
        foreach (Draft draft in drafts.Values)
        {
            remaining[draft] = draft.Dependencies.Count;
        }
        var ready = new SortedSet<string>(remaining.Where(p => p.Value == 0).Select(p => p.Key.Definition.Name), StringComparer.Ordinal);
        var ordered = new List<Draft>();
        while (ready.Count > 0)
        {
            string name = ready.Min!;
            ready.Remove(name);
            Draft current = drafts[name];
            ordered.Add(current);
            remaining.Remove(current);
            foreach (Draft dependent in remaining.Keys.Where(d => d.Dependencies.Contains(current)).ToList())
            {
                remaining[dependent]--;
                if (remaining[dependent] == 0)
                {
                    ready.Add(dependent.Definition.Name);
                }
            }
        }
        foreach (Draft draft in remaining.Keys)
        {
            blocked[draft.Definition.Name] = new BlockedAssembly(draft.Definition, new[] { "It is part of a reference cycle, or it references an assembly in one. Unity does not allow cyclic references." });
        }
        return ordered;
    }

    // Managed plug-ins that the profile's platform accepts, by file name. Unity allows one per name and platform.
    private Dictionary<string, PrecompiledPlugin> CompatiblePlugins(BuildProfile profile, IReadOnlyList<DefineEntry> globalDefines, List<string> problems)
    {
        var defines = new HashSet<string>(globalDefines.Select(entry => entry.Name), StringComparer.Ordinal);
        var plugins = new Dictionary<string, PrecompiledPlugin>(StringComparer.Ordinal);
        foreach (PrecompiledPlugin plugin in _catalog.Plugins)
        {
            if (!plugin.IsManaged
                || !plugin.Settings.IsCompatibleWith(profile.PluginPlatform)
                || DefineConstraints.FirstUnmet(plugin.Settings.DefineConstraints, defines) is not null)
            {
                continue;
            }
            if (!plugins.TryAdd(plugin.FileName, plugin))
            {
                problems.Add($"Multiple precompiled assemblies named {plugin.FileName} support this platform: {plugins[plugin.FileName].FullPath} and {plugin.FullPath}. Unity allows only one.");
            }
        }
        return plugins;
    }

    private PlannedAssembly Build(Draft draft, BuildProfile profile, Dictionary<string, PrecompiledPlugin> plugins, Dictionary<string, PlannedAssembly> planned)
    {
        AsmdefData data = draft.Definition.Data;
        var defines = new List<DefineEntry>(draft.GlobalDefines);
        var seen = new HashSet<string>(defines.Select(entry => entry.Name), StringComparer.Ordinal);
        AddDefines(defines, seen, draft.VersionDefines.Defines, VersionDefinesGroup);
        AddDefines(defines, seen, _profiles.CompileOnly.Defines, _profiles.CompileOnly.Id);
        if (data.IsEditorOnly)
        {
            AddDefines(defines, seen, _profiles.EditorOnlyAssembly.Defines, _profiles.EditorOnlyAssembly.Id);
        }

        var ignored = new List<IgnoredReference>(draft.Ignored);
        var precompiled = new List<string>();
        if (!data.OverrideReferences)
        {
            precompiled.AddRange(plugins.Values.Where(plugin => !plugin.Settings.IsExplicitlyReferenced).Select(plugin => plugin.FullPath));
        }
        else
        {
            foreach (string fileName in data.PrecompiledReferences)
            {
                if (plugins.TryGetValue(fileName, out PrecompiledPlugin? plugin))
                {
                    precompiled.Add(plugin.FullPath);
                }
                else
                {
                    ignored.Add(new IgnoredReference(fileName, "No managed plug-in with this file name supports this platform. Unity ignores such references."));
                }
            }
        }
        precompiled.Sort(StringComparer.OrdinalIgnoreCase);

        var engine = new List<string>();
        if (!data.NoEngineReferences)
        {
            engine.AddRange(_engineReferences(profile));
        }
        if (draft.Definition.NeedsCompilationPipelineCommon)
        {
            engine.Add(_compilationPipelineCommon);
        }

        bool playFabAdapter = _profiles.KitAssemblies.Contains(draft.Definition.Name);
        return new PlannedAssembly(
            draft.Definition,
            draft.ApiLevel,
            defines,
            draft.VersionDefines.Defines,
            draft.Dependencies.Select(dependency => planned[dependency.Definition.Name]).OrderBy(p => p.Name, StringComparer.Ordinal).ToList(),
            precompiled,
            engine,
            _systemReferences(draft.ApiLevel, profile.IsEditor && data.IsEditorOnly),
            ignored,
            draft.VersionDefines.Warnings,
            playFabAdapter ? _kitAnalyzers : Array.Empty<AnalyzerFile>(),
            SuppressesWarnings(draft.Definition, playFabAdapter),
            checksXmlDocumentation: playFabAdapter);
    }

    /// <summary>
    /// Unity passes -warn:0 for assemblies in immutable packages (UnityEditor.dll, CustomScriptAssembly.AssemblyFlags).
    /// This build differs on purpose: the PlayFab adapter never gets it, from any package source. A customer game often installs
    /// the PlayFab adapter from an immutable source, and its warnings must still fail the profile.
    /// </summary>
    internal static bool SuppressesWarnings(AssemblyDefinition definition, bool playFabAdapter)
    {
        return definition.Origin.IsImmutable && !playFabAdapter;
    }

    private static void AddDefines(List<DefineEntry> defines, HashSet<string> seen, IEnumerable<string> names, string group)
    {
        foreach (string name in names)
        {
            if (seen.Add(name))
            {
                defines.Add(new DefineEntry(name, group));
            }
        }
    }

    private sealed class Draft
    {
        public Draft(AssemblyDefinition definition, string apiLevel, IReadOnlyList<DefineEntry> globalDefines, VersionDefineResult versionDefines)
        {
            Definition = definition;
            ApiLevel = apiLevel;
            GlobalDefines = globalDefines;
            VersionDefines = versionDefines;
        }

        public AssemblyDefinition Definition { get; }

        public string ApiLevel { get; }

        public IReadOnlyList<DefineEntry> GlobalDefines { get; }

        public VersionDefineResult VersionDefines { get; }

        public List<Draft> Dependencies { get; } = new();

        public List<string> BlockedDependencies { get; } = new();

        public List<IgnoredReference> Ignored { get; } = new();
    }
}

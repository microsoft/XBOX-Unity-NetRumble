using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using AllocGate.Config;
using AllocGate.Findings;
using AllocGate.Reports;
using AllocGate.Rules;
using IlScan;
using IlScan.Analysis;
using IlScan.Debugging;
using IlScan.Graph;
using IlScan.Interop;
using IlScan.Metadata;
using IlScan.Text;

namespace AllocGate;

/// <summary>A hot-path entry point with its root methods.</summary>
internal sealed record ResolvedEntryPoint(EntryPointSummary Summary, IReadOnlyList<MethodDefinitionRef> Roots);

/// <summary>Loads the scanned assemblies, finds the hot paths, walks them into the class library, and judges every finding.</summary>
internal sealed class GateAnalysis
{
    private const string HotPathAttributeName = "HotPathAttribute";
    private const string AttributeEntryPointLabel = "Methods marked [HotPath]";
    private const string ConfiguredSource = "configuration";
    private const string AttributeSource = "attribute";
    private const string PdbExtension = ".pdb";
    private const char DefineSeparator = ',';
    private const string DefineOption = "define";

    private readonly GateInputs _inputs;
    private readonly GateOptions _options;

    public GateAnalysis(GateInputs inputs, GateOptions options)
    {
        _inputs = inputs;
        _options = options;
    }

    public GateResult Run()
    {
        using AssemblyCatalog catalog = AssemblyCatalog.LoadWithClassLibrary(_inputs.Files.Scanned.Select(dll => dll.Path).ToList(), _inputs.Files.ClassLibrary, _inputs.Files.References);
        if (_inputs.Files.BuildResultPath is string buildResult)
        {
            RequireBoundReferences(catalog, buildResult);
        }

        ScanSession session = ScanSession.Create(catalog, Path.GetFullPath(_options.SourceRoot));
        List<ScannedAssembly> scanned = ScanAssemblies(session);
        try
        {
            return Analyze(session, scanned);
        }
        finally
        {
            scanned.ForEach(assembly => assembly.Pdb.Dispose());
        }
    }

    private GateResult Analyze(ScanSession session, IReadOnlyList<ScannedAssembly> scanned)
    {
        AssemblyCatalog catalog = session.Catalog;
        VirtualDispatchIndex dispatch = VirtualDispatchIndex.Build(catalog.Scanned, session.Types, session.Members);
        List<ResolvedEntryPoint> entryPoints = ResolveEntryPoints(session, scanned)
            .Select(entryPoint => entryPoint with { Roots = WithImplementations(entryPoint.Roots, dispatch, session.Members) })
            .ToList();
        RequireIlBodies(entryPoints.Where(entryPoint => entryPoint.Summary.Source == ConfiguredSource), session.Names);
        List<MethodDefinitionRef> allRoots = entryPoints.SelectMany(entryPoint => entryPoint.Roots).Distinct().ToList();
        List<MethodDefinitionRef> externRoots = ExternRoots(entryPoints.Where(entryPoint => entryPoint.Summary.Source == AttributeSource));

        var bodies = new MethodBodies(scanned.Select(assembly => assembly.Decoded));
        var exceptionPaths = new ExceptionPaths(bodies, session.Members);
        var walk = new ClassLibraryWalk(catalog, session.Types, session.Members, dispatch, session.Classifier, exceptionPaths);
        var builder = new CallGraphBuilder(session.Types, session.Members, dispatch, catalog.Scanned.ToHashSet(), _inputs.Config.ReflectionEdges ?? [], walk);
        CallGraph graph = ReachableGraph.Build(allRoots, catalog, bodies, builder, walk);

        Dictionary<string, ReachabilityResult> results = entryPoints.ToDictionary(entryPoint => entryPoint.Summary.Id, entryPoint => ReachabilityResult.Compute(graph, entryPoint.Roots));
        var reach = new SiteReachability(entryPoints.Select(entryPoint => entryPoint.Summary.Id).ToList(), results, session.Names);
        HashSet<MethodDefinitionRef> reached = results.Values.SelectMany(result => result.ReachedMethods).ToHashSet();

        IReadOnlySet<AssemblyModule> sdk = ResolveSdkAssemblies(catalog);
        List<string> sdkNames = sdk.Select(module => module.AssemblyName).Order(StringComparer.Ordinal).ToList();
        var collector = new FindingCollector(session, bodies, exceptionPaths, new CallRules(new MarshalingCheck(session.Types), dispatch, sdk));
        CollectedFindings collected = collector.Collect(reached, externRoots, scanned);
        List<JudgedFinding> judged = Judge(collected.Findings, new ViaIndex(graph, allRoots, session.Names), reach);

        return new GateResult(
            RepoPath(session, _inputs.ConfigPath),
            _inputs.Config.Description,
            RepoPath(session, _inputs.AllowListPath),
            _inputs.AllowListDescription,
            _inputs.Files.BuildResultPath is string buildResult ? RepoPath(session, buildResult) : null,
            scanned.Select((assembly, index) => new AssemblyInput(assembly.Module.AssemblyName, RepoPath(session, assembly.DllPath), _inputs.Files.Scanned[index].Sha256)).ToList(),
            _inputs.Files.UnbuiltAssemblies,
            sdkNames,
            _inputs.Files.ClassLibrary.Folder,
            _inputs.Files.BoundFiles,
            entryPoints.Select(entryPoint => WithReachedCounts(entryPoint.Summary, results[entryPoint.Summary.Id], catalog)).ToList(),
            judged,
            _inputs.AllowList.Rules.Select((rule, index) => new RuleUse(index, rule, judged.Count(finding => finding.RuleIndex == index))).ToList(),
            collected.SetLastErrorCalls
                .OrderBy(call => call.CallerName, StringComparer.Ordinal)
                .ThenBy(call => call.ILOffset)
                .Select(call => new SetLastErrorReport(call, ReachOf(reach, call.Caller)))
                .ToList(),
            collected.SdkCalls
                .OrderBy(call => call.CallerName, StringComparer.Ordinal)
                .ThenBy(call => call.ILOffset)
                .ThenBy(call => call.SdkMethod, StringComparer.Ordinal)
                .Select(call => new SdkCallReport(call, ReachOf(reach, call.Caller)))
                .ToList(),
            GroupUnfollowed(WithoutSdkCalls(walk.Unfollowed, collected.SdkCalls), reach),
            collector.Declarations(scanned));
    }

    /// <summary>The calls that the walk did not follow, less the SDK calls, which the report lists on their own.</summary>
    private static List<UnfollowedCall> WithoutSdkCalls(IReadOnlyList<UnfollowedCall> unfollowed, IReadOnlyList<SdkCall> sdkCalls)
    {
        HashSet<(MethodDefinitionRef Caller, int ILOffset)> listedCalls = sdkCalls
            .Select(call => (call.Caller, call.ILOffset))
            .ToHashSet();
        return unfollowed.Where(call => !listedCalls.Contains((call.Caller, call.ILOffset))).ToList();
    }

    /// <summary>
    /// The SDK assemblies of the configuration. Each must be a reference of the scanned assemblies, so that a misspelled
    /// name cannot switch the listing off. With a build result, every reference is a file that the result names.
    /// </summary>
    private IReadOnlySet<AssemblyModule> ResolveSdkAssemblies(AssemblyCatalog catalog)
    {
        var modules = new HashSet<AssemblyModule>();
        foreach (string name in _inputs.Config.SdkAssemblies ?? [])
        {
            AssemblyModule? module = catalog.FindAssembly(name);
            if (module is null || catalog.IsScanned(module) || catalog.IsClassLibrary(module))
            {
                throw new ScanException($"SDK assembly '{name}' must be a reference of the scanned assemblies, outside the class library. Check the name in {_inputs.ConfigPath}.");
            }

            modules.Add(module);
        }

        return modules;
    }

    /// <summary>
    /// With a build result, every assembly that a scanned assembly references must load from a file that the result
    /// names: a reference of the compile, or the class library. So a result that leaves a reference out cannot change
    /// what the analysis sees.
    /// </summary>
    private static void RequireBoundReferences(AssemblyCatalog catalog, string buildResult)
    {
        foreach (AssemblyModule module in catalog.Scanned)
        {
            MetadataReader reader = module.Reader;
            foreach (AssemblyReferenceHandle handle in reader.AssemblyReferences)
            {
                string name = reader.GetString(reader.GetAssemblyReference(handle).Name);
                if (catalog.FindAssembly(name) is null)
                {
                    throw BindingErrors.Mismatch($"{module.AssemblyName} references {name}, but {buildResult} names no file for it.");
                }
            }
        }
    }

    private List<ScannedAssembly> ScanAssemblies(ScanSession session)
    {
        var scanned = new List<ScannedAssembly>();
        try
        {
            for (int i = 0; i < session.Catalog.Scanned.Count; i++)
            {
                AssemblyModule module = session.Catalog.Scanned[i];
                string dll = _inputs.Files.Scanned[i].Path;
                PortablePdb pdb = PortablePdb.Open(Path.ChangeExtension(dll, PdbExtension));
                DecodedAssembly decoded = DecodedAssembly.Decode(module);
                scanned.Add(new ScannedAssembly(dll, module, pdb, decoded, AllocationScanner.Scan(decoded, session.Classifier, pdb, session.SourceRoot)));
            }
        }
        catch (ScanException)
        {
            scanned.ForEach(assembly => assembly.Pdb.Dispose());
            throw;
        }

        return scanned;
    }

    /// <summary>The configured entry points in file order, then the group of methods marked [HotPath].</summary>
    private List<ResolvedEntryPoint> ResolveEntryPoints(ScanSession session, IReadOnlyList<ScannedAssembly> scanned)
    {
        IReadOnlySet<string> defines = scanned
            .SelectMany(assembly => assembly.Pdb.ReadCompilationInfo().Option(DefineOption).Split(DefineSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToHashSet(StringComparer.Ordinal);
        var selectors = new MethodSelectorResolver(session.Catalog.Scanned, defines);
        var entryPoints = new List<ResolvedEntryPoint>();
        foreach (GateEntryPoint entryPoint in _inputs.Config.EntryPoints ?? [])
        {
            List<MethodDefinitionRef> roots = entryPoint.Methods.Select(selectors.Resolve).SelectMany(result => result.Methods).Distinct().ToList();
            entryPoints.Add(new ResolvedEntryPoint(Summary(entryPoint.Id, entryPoint.Label, ConfiguredSource, roots, session.Names), roots));
        }

        IReadOnlyList<MethodDefinitionRef> marked = AttributedMethods.Find(session.Catalog.Scanned, HotPathAttributeName);
        List<string> both = entryPoints.SelectMany(entryPoint => entryPoint.Roots).Intersect(marked).Select(session.Names.Full).ToList();
        if (both.Count > 0)
        {
            throw new ScanException("These methods carry [HotPath] and are also configured entry points. Remove them from the configuration, "
                + "because the attribute is the one source of truth: " + string.Join("; ", both));
        }

        if (marked.Count > 0)
        {
            entryPoints.Add(new ResolvedEntryPoint(Summary(GateInputs.AttributeEntryPointId, AttributeEntryPointLabel, AttributeSource, marked, session.Names), marked));
        }

        return entryPoints;
    }

    /// <summary>
    /// A configured entry point must have an IL body, so that the gate can check what it runs. A selector that picks an
    /// extern method, such as a P/Invoke declaration, is a configuration error.
    /// </summary>
    private void RequireIlBodies(IEnumerable<ResolvedEntryPoint> configured, MethodNames names)
    {
        foreach (ResolvedEntryPoint entryPoint in configured)
        {
            List<string> externs = ExternRoots([entryPoint]).Select(method => $"{names.Full(method)} ({ExternEntryPoints.Kind(method)})").ToList();
            if (externs.Count > 0)
            {
                throw new ScanException($"{_inputs.ConfigPath}: entry point \"{entryPoint.Summary.Id}\" selects methods without an IL body: "
                    + string.Join("; ", externs) + ". A hot-path entry point needs one. Select the managed method that calls them instead.");
            }
        }
    }

    /// <summary>The roots of <paramref name="entryPoints"/> that have no IL body. A method marked [HotPath] among them is a finding.</summary>
    private static List<MethodDefinitionRef> ExternRoots(IEnumerable<ResolvedEntryPoint> entryPoints) =>
        entryPoints.SelectMany(entryPoint => entryPoint.Roots).Where(ExternEntryPoints.IsExtern).Distinct().ToList();

    private List<JudgedFinding> Judge(IReadOnlyList<Finding> findings, ViaIndex via, SiteReachability reach) =>
        findings
            .Select(finding =>
            {
                FindingStatus? notJudged = NotJudged(finding);
                int rule = notJudged is null && FindingCategories.CanBeAllowed(finding.Category) ? _inputs.AllowList.FirstMatch(finding, via) : AllowList.NoRule;
                FindingStatus status = notJudged ?? (rule == AllowList.NoRule ? FindingStatus.Failed : FindingStatus.Allowed);
                return new JudgedFinding(finding, ReachOf(reach, finding.Method), status, rule);
            })
            .OrderBy(finding => finding.Status)
            .ThenBy(finding => finding.Finding.Origin)
            .ThenBy(finding => finding.Finding.File, StringComparer.Ordinal)
            .ThenBy(finding => finding.Finding.Line)
            .ThenBy(finding => finding.Finding.MethodName, StringComparer.Ordinal)
            .ThenBy(finding => finding.Finding.ILOffset)
            .ThenBy(finding => finding.Finding.Category, StringComparer.Ordinal)
            .ThenBy(finding => finding.Finding.Method.Module.AssemblyName, StringComparer.Ordinal)
            .ToList();

    /// <summary>The bound of the class-library walk: it lists these class-library findings and does not judge them.</summary>
    private static FindingStatus? NotJudged(Finding finding) => finding.Origin != FindingOrigin.ClassLibrary
        ? null
        : finding.ExceptionPath ? FindingStatus.ExceptionPath
        : finding.TransientBox ? FindingStatus.TransientBox
        : null;

    private static List<UnfollowedGroup> GroupUnfollowed(IReadOnlyList<UnfollowedCall> calls, SiteReachability reach) =>
        calls
            .GroupBy(call => (call.Reason, call.Target, call.TargetAssembly))
            .Select(group => new UnfollowedGroup(group.Key.Reason, group.Key.Target, group.Key.TargetAssembly, group.Count(),
                group.Select(call => ReachOf(reach, call.Caller)).OrderBy(found => found.Depth).ThenBy(found => found.Chain, StringComparer.Ordinal).First().Chain))
            .OrderBy(group => group.Reason)
            .ThenBy(group => group.Target, StringComparer.Ordinal)
            .ThenBy(group => group.TargetAssembly, StringComparer.Ordinal)
            .ToList();

    /// <summary>A virtual or abstract root also stands for its overrides and implementations in the scanned assemblies.</summary>
    private static List<MethodDefinitionRef> WithImplementations(IReadOnlyList<MethodDefinitionRef> roots, VirtualDispatchIndex dispatch, MemberResolver members) =>
        roots.Concat(roots.SelectMany(root => dispatch.Implementations(members.Describe(root), null))).Distinct().ToList();

    private static FindingReach ReachOf(SiteReachability reach, MethodDefinitionRef method)
    {
        SiteReach best = reach.Best(method) ?? throw new ScanException("A finding's method is not reached from any entry point.");
        return new FindingReach(reach.For(method).Select(found => found.EntryPointId).ToList(), best.Depth, best.Chain);
    }

    private static EntryPointSummary Summary(string id, string label, string source, IReadOnlyList<MethodDefinitionRef> roots, MethodNames names) =>
        new(id, label, source, roots.Select(names.Full).ToList(), 0, 0);

    private static EntryPointSummary WithReachedCounts(EntryPointSummary summary, ReachabilityResult result, AssemblyCatalog catalog) =>
        summary with
        {
            ReachedScanned = result.ReachedMethods.Count(method => catalog.IsScanned(method.Module)),
            ReachedClassLibrary = result.ReachedMethods.Count(method => catalog.IsClassLibrary(method.Module)),
        };

    /// <summary>The path relative to the source root with forward slashes, or the full path when it is outside the source root.</summary>
    private static string RepoPath(ScanSession session, string path)
    {
        string relative = Path.GetRelativePath(session.SourceRoot, path);
        return relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relative)
            ? Path.GetFullPath(path)
            : Markdown.RepoPath(relative);
    }
}

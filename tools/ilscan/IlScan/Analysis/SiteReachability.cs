using System.Collections.Generic;
using System.Linq;
using IlScan.Graph;
using IlScan.Metadata;

namespace IlScan.Analysis;

/// <summary>How one entry point reaches a method: minimum depth and one shortest example chain.</summary>
public sealed record SiteReach(string EntryPointId, int Depth, string Chain);

/// <summary>Joins allocation sites with per-entry-point reachability (chains are formatted once per method).</summary>
public sealed class SiteReachability
{
    private readonly IReadOnlyList<string> _entryPointIds;
    private readonly IReadOnlyDictionary<string, ReachabilityResult> _results;
    private readonly MethodNames _names;
    private readonly Dictionary<MethodDefinitionRef, IReadOnlyList<SiteReach>> _byMethod = new();

    /// <param name="entryPointIds">Entry point ids in report order; each has a result in <paramref name="results"/>.</param>
    public SiteReachability(IReadOnlyList<string> entryPointIds, IReadOnlyDictionary<string, ReachabilityResult> results, MethodNames names)
    {
        _entryPointIds = entryPointIds;
        _results = results;
        _names = names;
    }

    public ReachabilityResult ResultFor(string entryPointId) => _results[entryPointId];

    /// <summary>Entry points that reach <paramref name="method"/>, in report order.</summary>
    public IReadOnlyList<SiteReach> For(MethodDefinitionRef method)
    {
        if (!_byMethod.TryGetValue(method, out IReadOnlyList<SiteReach>? reaches))
        {
            reaches = Compute(method);
            _byMethod[method] = reaches;
        }

        return reaches;
    }

    public SiteReach? For(MethodDefinitionRef method, string entryPointId) =>
        For(method).FirstOrDefault(reach => reach.EntryPointId == entryPointId);

    /// <summary>The reach with the smallest depth; ties go to the earlier entry point.</summary>
    public SiteReach? Best(MethodDefinitionRef method) =>
        For(method).OrderBy(reach => reach.Depth).FirstOrDefault();

    private IReadOnlyList<SiteReach> Compute(MethodDefinitionRef method)
    {
        var reaches = new List<SiteReach>();
        foreach (string entryPointId in _entryPointIds)
        {
            ReachabilityResult result = _results[entryPointId];
            if (result.TryGetDepth(method, out int depth))
            {
                reaches.Add(new SiteReach(entryPointId, depth, ChainFormatter.Format(result.ChainTo(method), _names)));
            }
        }

        return reaches;
    }
}

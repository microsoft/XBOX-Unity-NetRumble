using System.Collections.Generic;
using IlScan.Metadata;

namespace IlScan.Graph;

/// <summary>Call graph: caller method to (callee, edge kind), in IL order, without duplicates.</summary>
public sealed class CallGraph
{
    private static readonly IReadOnlyList<CallEdge> NoEdges = [];
    private readonly Dictionary<MethodDefinitionRef, List<CallEdge>> _edges = new();
    private readonly HashSet<(MethodDefinitionRef Caller, CallEdge Edge)> _seen = new();

    public int EdgeCount => _seen.Count;

    public void Add(MethodDefinitionRef caller, MethodDefinitionRef callee, EdgeKind kind)
    {
        var edge = new CallEdge(callee, kind);
        if (!_seen.Add((caller, edge)))
        {
            return;
        }

        if (!_edges.TryGetValue(caller, out List<CallEdge>? list))
        {
            list = new List<CallEdge>();
            _edges[caller] = list;
        }

        list.Add(edge);
    }

    public IReadOnlyList<CallEdge> EdgesFrom(MethodDefinitionRef caller) =>
        _edges.TryGetValue(caller, out List<CallEdge>? list) ? list : NoEdges;
}

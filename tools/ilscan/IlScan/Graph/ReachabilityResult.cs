using System.Collections.Generic;
using IlScan.Metadata;

namespace IlScan.Graph;

/// <summary>One step of an example call chain: the method and the edge kind used to arrive at it.</summary>
public readonly record struct CallStep(MethodDefinitionRef Method, EdgeKind ArrivedBy, bool IsRoot);

/// <summary>Minimum call depth from a set of root methods, with one preferred shortest predecessor per method.</summary>
public sealed class ReachabilityResult
{
    private readonly Dictionary<MethodDefinitionRef, Visit> _visits;

    private ReachabilityResult(Dictionary<MethodDefinitionRef, Visit> visits) => _visits = visits;

    public int ReachedMethodCount => _visits.Count;

    /// <summary>Every reached method, roots included.</summary>
    public IEnumerable<MethodDefinitionRef> ReachedMethods => _visits.Keys;

    public static ReachabilityResult Compute(CallGraph graph, IReadOnlyList<MethodDefinitionRef> roots)
    {
        var visits = new Dictionary<MethodDefinitionRef, Visit>();
        var queue = new Queue<MethodDefinitionRef>();
        foreach (MethodDefinitionRef root in roots)
        {
            if (visits.TryAdd(root, Visit.Root))
            {
                queue.Enqueue(root);
            }
        }

        while (queue.Count > 0)
        {
            MethodDefinitionRef caller = queue.Dequeue();
            int calleeDepth = visits[caller].Depth + 1;
            foreach (CallEdge edge in graph.EdgesFrom(caller))
            {
                if (!visits.TryGetValue(edge.Callee, out Visit existing))
                {
                    visits[edge.Callee] = new Visit(calleeDepth, caller, edge.Kind, false);
                    queue.Enqueue(edge.Callee);
                }
                else if (!existing.IsRoot && existing.Depth == calleeDepth && edge.Kind < existing.Kind)
                {
                    visits[edge.Callee] = existing with { Predecessor = caller, Kind = edge.Kind };
                }
            }
        }

        return new ReachabilityResult(visits);
    }

    public bool TryGetDepth(MethodDefinitionRef method, out int depth)
    {
        bool reached = _visits.TryGetValue(method, out Visit visit);
        depth = visit.Depth;
        return reached;
    }

    /// <summary>Root-to-method chain following the preferred predecessors.</summary>
    public IReadOnlyList<CallStep> ChainTo(MethodDefinitionRef method)
    {
        var steps = new List<CallStep>();
        MethodDefinitionRef current = method;
        while (_visits.TryGetValue(current, out Visit visit))
        {
            steps.Insert(0, new CallStep(current, visit.Kind, visit.IsRoot));
            if (visit.IsRoot)
            {
                break;
            }

            current = visit.Predecessor;
        }

        return steps;
    }

    private readonly record struct Visit(int Depth, MethodDefinitionRef Predecessor, EdgeKind Kind, bool IsRoot)
    {
        public static readonly Visit Root = new(0, default, EdgeKind.Direct, true);
    }
}

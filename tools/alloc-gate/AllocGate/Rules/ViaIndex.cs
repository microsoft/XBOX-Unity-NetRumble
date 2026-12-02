using System.Collections.Generic;
using IlScan.Graph;
using IlScan.Metadata;

namespace AllocGate.Rules;

/// <summary>
/// Answers "does every hot-path chain to this method pass through a method with this name?". It finds the methods that
/// the roots reach without entering a method with that name; any reached method outside that set is reached only
/// through the named method.
/// </summary>
internal sealed class ViaIndex
{
    private readonly CallGraph _graph;
    private readonly IReadOnlyList<MethodDefinitionRef> _roots;
    private readonly MethodNames _names;
    private readonly Dictionary<string, HashSet<MethodDefinitionRef>> _reachedAvoiding = new();

    public ViaIndex(CallGraph graph, IReadOnlyList<MethodDefinitionRef> roots, MethodNames names)
    {
        _graph = graph;
        _roots = roots;
        _names = names;
    }

    public bool OnlyThrough(MethodDefinitionRef method, string via) =>
        MethodNamePattern.Matches(_names.Full(method), via) || !ReachedAvoiding(via).Contains(method);

    private HashSet<MethodDefinitionRef> ReachedAvoiding(string via)
    {
        if (_reachedAvoiding.TryGetValue(via, out HashSet<MethodDefinitionRef>? cached))
        {
            return cached;
        }

        var reached = new HashSet<MethodDefinitionRef>();
        var queue = new Queue<MethodDefinitionRef>();
        foreach (MethodDefinitionRef root in _roots)
        {
            Visit(root, via, reached, queue);
        }

        while (queue.Count > 0)
        {
            foreach (CallEdge edge in _graph.EdgesFrom(queue.Dequeue()))
            {
                Visit(edge.Callee, via, reached, queue);
            }
        }

        _reachedAvoiding[via] = reached;
        return reached;
    }

    private void Visit(MethodDefinitionRef method, string via, HashSet<MethodDefinitionRef> reached, Queue<MethodDefinitionRef> queue)
    {
        if (!MethodNamePattern.Matches(_names.Full(method), via) && reached.Add(method))
        {
            queue.Enqueue(method);
        }
    }
}

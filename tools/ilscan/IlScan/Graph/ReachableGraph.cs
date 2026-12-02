using System.Collections.Generic;
using IlScan.Analysis;
using IlScan.Metadata;

namespace IlScan.Graph;

/// <summary>
/// Builds the call graph of everything that a set of root methods can reach: scanned methods get every edge kind of
/// <see cref="CallGraphBuilder"/>, and class-library methods get the bounded edges of <see cref="ClassLibraryWalk"/>.
/// The walk also records the unresolved implicit boxes of every reached method.
/// </summary>
public static class ReachableGraph
{
    public static CallGraph Build(IReadOnlyList<MethodDefinitionRef> roots, AssemblyCatalog catalog, MethodBodies bodies,
        CallGraphBuilder builder, ClassLibraryWalk walk)
    {
        var graph = new CallGraph();
        var expanded = new HashSet<MethodDefinitionRef>();
        var queue = new Queue<MethodDefinitionRef>(roots);
        while (queue.Count > 0)
        {
            MethodDefinitionRef method = queue.Dequeue();
            if (!expanded.Add(method))
            {
                continue;
            }

            if (bodies.Find(method) is DecodedMethod body)
            {
                if (catalog.IsScanned(method.Module))
                {
                    builder.AddEdgesOf(graph, body);
                    walk.AddUnresolvedBoxesOf(body);
                }
                else if (catalog.IsClassLibrary(method.Module))
                {
                    walk.AddEdgesOf(graph, body);
                    walk.AddUnresolvedBoxesOf(body);
                }
            }

            foreach (CallEdge edge in graph.EdgesFrom(method))
            {
                queue.Enqueue(edge.Callee);
            }
        }

        return graph;
    }
}

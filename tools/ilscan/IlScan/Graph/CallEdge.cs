using System.Collections.Generic;
using IlScan.Metadata;

namespace IlScan.Graph;

/// <summary>How a caller reaches a callee. Lower values are preferred when picking an example chain.</summary>
public enum EdgeKind
{
    /// <summary>call, callvirt to the exact target, or newobj of a constructor.</summary>
    Direct = 0,

    /// <summary>First access to a static member runs the type's static constructor.</summary>
    StaticInit = 1,

    /// <summary>The body of an async method runs in its state machine's MoveNext ([AsyncStateMachine], [AsyncIteratorStateMachine]).</summary>
    AsyncStateMachine = 2,

    /// <summary>The body of an iterator, such as a Unity coroutine, runs in its state machine's MoveNext ([IteratorStateMachine]).</summary>
    IteratorStateMachine = 3,

    /// <summary>callvirt resolved by class-hierarchy analysis to an override or interface implementation.</summary>
    VirtualDispatch = 4,

    /// <summary>ldftn/ldvirtftn: the callee becomes a delegate that may be invoked later.</summary>
    ViaDelegate = 5,

    /// <summary>Configured reflection edge (for example ObjectPool.Retrieve&lt;T&gt; invoking T's constructor).</summary>
    ViaReflection = 6,
}

public static class EdgeKindLabels
{
    private static readonly Dictionary<EdgeKind, string> Labels = new()
    {
        [EdgeKind.Direct] = string.Empty,
        [EdgeKind.StaticInit] = "static-init",
        [EdgeKind.AsyncStateMachine] = "async-state-machine",
        [EdgeKind.IteratorStateMachine] = "iterator-state-machine",
        [EdgeKind.VirtualDispatch] = "virtual",
        [EdgeKind.ViaDelegate] = "via-delegate",
        [EdgeKind.ViaReflection] = "via-reflection",
    };

    public static string Label(EdgeKind kind) => Labels[kind];
}

public readonly record struct CallEdge(MethodDefinitionRef Callee, EdgeKind Kind);

using System.Collections.Generic;
using System.Reflection.Metadata;
using IlScan.Analysis;
using IlScan.IL;
using IlScan.Interop;
using IlScan.Metadata;

namespace IlScan.Graph;

/// <summary>Why the class-library walk did not follow a call.</summary>
public enum UnfollowedReason
{
    /// <summary>A virtual or interface call that the walk cannot pin to one class-library method.</summary>
    Virtual,

    /// <summary>The target has no IL body: runtime code (an internal call) or another method without IL.</summary>
    NoIlBody,

    /// <summary>A delegate's Invoke method: the IL does not say which method the delegate holds.</summary>
    DelegateInvoke,

    /// <summary>The target is in an assembly that is neither scanned nor part of the class library, such as UnityEngine.</summary>
    OutsideClassLibrary,

    /// <summary>
    /// No assembly in the catalog defines the target, or a type that decides whether a <c>constrained.</c> call to it boxes.
    /// </summary>
    Unresolved,
}

/// <summary>A call that the walk did not follow, at a call instruction of a reached method.</summary>
public sealed record UnfollowedCall(MethodDefinitionRef Caller, int ILOffset, string Target, string TargetAssembly, UnfollowedReason Reason);

/// <summary>
/// Follows calls from scanned code into the class library, and from there to other class-library methods. The walk
/// follows a call only when the IL names exactly one class-library method: call, newobj of a value type, callvirt of a
/// method that cannot be overridden, of a method on a sealed type, or with a <c>constrained.</c> prefix of a known type.
/// It does not follow a call that is itself an allocation site (the site is reported already), a call on an exception
/// path, a call to a method that never returns normally, delegates created inside the class library, or static
/// constructors of class-library types. It records the other calls that it does not follow, and the <c>constrained.</c>
/// calls of reached methods whose implicit box the classifier cannot decide.
/// </summary>
public sealed class ClassLibraryWalk : IExternalCallHandler
{
    private const string DelegateInvokeName = "Invoke";

    private readonly AssemblyCatalog _catalog;
    private readonly TypeKindResolver _types;
    private readonly MemberResolver _members;
    private readonly VirtualDispatchIndex _dispatch;
    private readonly AllocationClassifier _classifier;
    private readonly ExceptionPaths _exceptionPaths;
    private readonly List<UnfollowedCall> _unfollowed = new();

    public ClassLibraryWalk(AssemblyCatalog catalog, TypeKindResolver types, MemberResolver members, VirtualDispatchIndex dispatch,
        AllocationClassifier classifier, ExceptionPaths exceptionPaths)
    {
        _catalog = catalog;
        _types = types;
        _members = members;
        _dispatch = dispatch;
        _classifier = classifier;
        _exceptionPaths = exceptionPaths;
    }

    public IReadOnlyList<UnfollowedCall> Unfollowed => _unfollowed.AsReadOnly();

    /// <summary>A call from scanned code to a method outside the scanned assemblies.</summary>
    public void OnExternalCall(CallGraph graph, DecodedMethod caller, int index, MethodTarget target) => Follow(graph, caller, index, target);

    /// <summary>Adds the edges of one class-library method that the walk reached.</summary>
    public void AddEdgesOf(CallGraph graph, DecodedMethod method)
    {
        for (int index = 0; index < method.Instructions.Length; index++)
        {
            ILInstruction instruction = method.Instructions[index];
            if (instruction.Code is ILOpCode.Call or ILOpCode.Callvirt or ILOpCode.Newobj)
            {
                Follow(graph, method, index, _members.ResolveMethod(method.Module, instruction.TokenHandle, method.Generics));
            }
        }
    }

    /// <summary>
    /// Records each <c>constrained.</c> callvirt of a reached method, scanned or class library, whose implicit box the
    /// classifier cannot decide because a type does not resolve. Such a call has no finding, so it is unresolved.
    /// </summary>
    public void AddUnresolvedBoxesOf(DecodedMethod method)
    {
        for (int index = 0; index < method.Instructions.Length; index++)
        {
            if (_classifier.UnresolvedImplicitBox(method, index) is UnresolvedBox box)
            {
                Record(method, index, box.Target, box.Target.Definition?.Module.AssemblyName ?? string.Empty, UnfollowedReason.Unresolved);
            }
        }
    }

    private void Follow(CallGraph graph, DecodedMethod caller, int index, MethodTarget target)
    {
        if ((target.Definition is MethodDefinitionRef declared && MarshalingCheck.IsPInvoke(declared))
            || _exceptionPaths.IsOnExceptionPath(caller, index)
            || _classifier.Classify(caller, index).Count > 0)
        {
            return;
        }

        if (target.Definition is null)
        {
            Record(caller, index, target, string.Empty, UnfollowedReason.Unresolved);
            return;
        }

        MethodDefinitionRef? exact = _dispatch.ExactTargetOf(caller, index, target.Definition.Value);
        if (exact is not MethodDefinitionRef method)
        {
            Record(caller, index, target, target.Definition.Value.Module.AssemblyName, UnfollowedReason.Virtual);
        }
        else if (_catalog.IsScanned(method.Module))
        {
            // The call graph builder already added the scanned implementation through class-hierarchy analysis.
        }
        else if (!_catalog.IsClassLibrary(method.Module))
        {
            Record(caller, index, target, method.Module.AssemblyName, UnfollowedReason.OutsideClassLibrary);
        }
        else if (IsDelegateInvoke(method))
        {
            Record(caller, index, target, method.Module.AssemblyName, UnfollowedReason.DelegateInvoke);
        }
        else if (method.Definition.RelativeVirtualAddress == 0)
        {
            Record(caller, index, target, method.Module.AssemblyName, UnfollowedReason.NoIlBody);
        }
        else if (!_exceptionPaths.NeverReturns(method))
        {
            graph.Add(caller.Method, method, EdgeKind.Direct);
        }
    }

    private bool IsDelegateInvoke(MethodDefinitionRef method) =>
        method.Module.Reader.StringComparer.Equals(method.Definition.Name, DelegateInvokeName) && _types.IsDelegate(method.DeclaringType);

    private void Record(DecodedMethod caller, int index, MethodTarget target, string assembly, UnfollowedReason reason) =>
        _unfollowed.Add(new UnfollowedCall(caller.Method, caller.Instructions[index].Offset, MethodDisplay.Format(target, NameStyle.Full), assembly, reason));
}

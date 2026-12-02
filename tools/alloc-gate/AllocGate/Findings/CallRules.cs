using System.Collections.Generic;
using System.Reflection;
using IlScan.Analysis;
using IlScan.Graph;
using IlScan.Interop;
using IlScan.Metadata;

namespace AllocGate.Findings;

/// <summary>
/// The rules that the gate applies to each call of a reached method. A P/Invoke call must need no marshaling.
/// A call from scanned code into the C# code of an SDK assembly, such as the PlayFab SDK, is an SDK call: the gate lists
/// it and does not judge it, because it does not scan the SDK.
/// </summary>
internal sealed class CallRules
{
    private readonly MarshalingCheck _marshaling;
    private readonly VirtualDispatchIndex _dispatch;
    private readonly IReadOnlySet<AssemblyModule> _sdk;

    public CallRules(MarshalingCheck marshaling, VirtualDispatchIndex dispatch, IReadOnlySet<AssemblyModule> sdk)
    {
        _marshaling = marshaling;
        _dispatch = dispatch;
        _sdk = sdk;
    }

    public MarshalingResult CheckPInvoke(MethodDefinitionRef pinvoke) => _marshaling.Check(pinvoke);

    /// <summary>
    /// The method of an SDK assembly whose C# code the call at <paramref name="index"/> runs; null when it runs none.
    /// When the IL leaves the target to virtual dispatch, the rule takes <paramref name="declared"/>, even an abstract
    /// method, because dispatch can run the SDK assembly's own implementations.
    /// </summary>
    public MethodDefinitionRef? SdkTarget(DecodedMethod caller, int index, MethodDefinitionRef declared)
    {
        MethodDefinitionRef target = _dispatch.ExactTargetOf(caller, index, declared) ?? declared;
        return _sdk.Contains(target.Module) && RunsSdkCode(target) ? target : null;
    }

    /// <summary>
    /// Every method of an SDK assembly runs the SDK's C# code, except a P/Invoke declaration and a delegate member that
    /// the runtime implements.
    /// </summary>
    private static bool RunsSdkCode(MethodDefinitionRef method) =>
        !MarshalingCheck.IsPInvoke(method)
        && (method.Definition.ImplAttributes & MethodImplAttributes.CodeTypeMask) != MethodImplAttributes.Runtime;
}

using System.Reflection;
using IlScan.Interop;
using IlScan.Metadata;

namespace AllocGate.Findings;

/// <summary>
/// A hot-path entry point needs an IL body, so that the gate can check what it runs. A method without
/// one is extern when it is not abstract: a P/Invoke declaration, an internal call, or a method that the runtime
/// implements. An abstract entry point is not extern: it stands for its overrides and implementations.
/// </summary>
internal static class ExternEntryPoints
{
    public static bool IsExtern(MethodDefinitionRef method) =>
        method.Definition.RelativeVirtualAddress == 0 && (method.Definition.Attributes & MethodAttributes.Abstract) == 0;

    /// <summary>What kind of extern method <paramref name="method"/> is, in words for the reports.</summary>
    public static string Kind(MethodDefinitionRef method)
    {
        MethodImplAttributes implementation = method.Definition.ImplAttributes;
        return MarshalingCheck.IsPInvoke(method) ? "a P/Invoke declaration"
            : (implementation & MethodImplAttributes.InternalCall) != 0 ? "an internal call"
            : (implementation & MethodImplAttributes.CodeTypeMask) == MethodImplAttributes.Runtime ? "a method that the runtime implements"
            : "an extern method without IL";
    }
}

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using IlScan.IL;
using IlScan.Metadata;

namespace IlScan.Analysis;

/// <summary>A method with its decoded IL and generic-parameter names.</summary>
public sealed record DecodedMethod(MethodDefinitionRef Method, ShapeGenericContext Generics, ImmutableArray<ILInstruction> Instructions)
{
    private const string StaticConstructorName = ".cctor";

    public AssemblyModule Module => Method.Module;

    public MethodDefinitionHandle Handle => Method.Handle;

    public bool IsStaticConstructor => Module.Reader.StringComparer.Equals(Method.Definition.Name, StaticConstructorName);

    /// <summary>Decodes the IL body of <paramref name="method"/>; null when it has none (abstract, extern or runtime-implemented).</summary>
    public static DecodedMethod? Decode(MethodDefinitionRef method)
    {
        if (method.Definition.RelativeVirtualAddress == 0)
        {
            return null;
        }

        return new DecodedMethod(method, MemberResolver.NamesContext(method), DecodeBody(method));
    }

    /// <summary>The type of a <c>constrained.</c> prefix directly before the instruction at <paramref name="index"/>, if any.</summary>
    public TypeShape? ConstrainedTypeAt(int index)
    {
        if (index == 0)
        {
            return null;
        }

        ILInstruction previous = Instructions[index - 1];
        return previous.Code == ILOpCode.Constrained ? Module.Shapes.FromTypeHandle(previous.TokenHandle, Generics) : null;
    }

    private static ImmutableArray<ILInstruction> DecodeBody(MethodDefinitionRef method)
    {
        try
        {
            return ILDecoder.Decode(method.Module.GetMethodBody(method.Definition).GetILReader());
        }
        catch (Exception ex) when (ex is InvalidOperationException or BadImageFormatException)
        {
            throw new ScanException(
                $"Cannot decode IL of method token 0x{MetadataTokens.GetToken(method.Handle):X8} in {method.Module.AssemblyName}: {ex.Message}");
        }
    }
}

/// <summary>Decodes every method body of one assembly once, so all analyses share the same instructions.</summary>
public sealed class DecodedAssembly
{
    private readonly Dictionary<MethodDefinitionHandle, DecodedMethod> _byHandle;

    private DecodedAssembly(AssemblyModule module, IReadOnlyList<DecodedMethod> methods)
    {
        Module = module;
        Methods = methods;
        _byHandle = new Dictionary<MethodDefinitionHandle, DecodedMethod>(methods.Count);
        foreach (DecodedMethod method in methods)
        {
            _byHandle[method.Handle] = method;
        }
    }

    public AssemblyModule Module { get; }

    public IReadOnlyList<DecodedMethod> Methods { get; }

    public static DecodedAssembly Decode(AssemblyModule module)
    {
        var methods = new List<DecodedMethod>();
        foreach (MethodDefinitionHandle handle in module.Reader.MethodDefinitions)
        {
            if (DecodedMethod.Decode(new MethodDefinitionRef(module, handle)) is DecodedMethod method)
            {
                methods.Add(method);
            }
        }

        return new DecodedAssembly(module, methods);
    }

    public DecodedMethod? Find(MethodDefinitionHandle handle) => _byHandle.TryGetValue(handle, out DecodedMethod? method) ? method : null;
}

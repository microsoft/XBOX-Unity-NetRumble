using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using IlScan.Analysis;
using IlScan.Config;
using IlScan.IL;
using IlScan.Metadata;

namespace IlScan.Graph;

/// <summary>
/// Receives each call, callvirt and newobj whose target is not in a scanned assembly. The class-library walk uses it
/// to decide which class-library methods to follow. The audit ignores such calls.
/// </summary>
public interface IExternalCallHandler
{
    void OnExternalCall(CallGraph graph, DecodedMethod caller, int index, MethodTarget target);
}

/// <summary>Ignores calls that leave the scanned assemblies.</summary>
public sealed class IgnoreExternalCalls : IExternalCallHandler
{
    public static readonly IgnoreExternalCalls Instance = new();

    private IgnoreExternalCalls()
    {
    }

    public void OnExternalCall(CallGraph graph, DecodedMethod caller, int index, MethodTarget target)
    {
    }
}

/// <summary>
/// Builds the call graph of the scanned assemblies from decoded IL: call, callvirt (+ class-hierarchy dispatch), newobj,
/// ldftn/ldvirtftn (via-delegate), static-constructor triggers, the state machines of async methods and iterators, and
/// configured reflection edges.
/// </summary>
public sealed class CallGraphBuilder
{
    private const string StaticConstructorName = ".cctor";
    private const string InstanceConstructorName = ".ctor";
    private const string MoveNextMethod = "MoveNext";

    private readonly IReadOnlySet<AssemblyModule> _scanned;
    private readonly TypeKindResolver _types;
    private readonly MemberResolver _members;
    private readonly VirtualDispatchIndex _dispatch;
    private readonly IReadOnlyList<ReflectionEdgeRule> _reflectionRules;
    private readonly IExternalCallHandler _externalCalls;
    private readonly Dictionary<TypeDefinitionRef, MethodDefinitionRef?> _staticConstructors = new();

    public CallGraphBuilder(TypeKindResolver types, MemberResolver members, VirtualDispatchIndex dispatch, IReadOnlySet<AssemblyModule> scanned,
        IReadOnlyList<ReflectionEdgeRule> reflectionRules, IExternalCallHandler externalCalls)
    {
        _types = types;
        _members = members;
        _dispatch = dispatch;
        _scanned = scanned;
        _reflectionRules = reflectionRules;
        _externalCalls = externalCalls;
    }

    /// <summary>The edges of every method of the given assemblies.</summary>
    public CallGraph Build(IReadOnlyList<DecodedAssembly> assemblies)
    {
        var graph = new CallGraph();
        foreach (DecodedAssembly assembly in assemblies)
        {
            foreach (DecodedMethod method in assembly.Methods)
            {
                AddEdgesOf(graph, method);
            }
        }

        return graph;
    }

    /// <summary>Adds the edges of one method of a scanned assembly.</summary>
    public void AddEdgesOf(CallGraph graph, DecodedMethod method)
    {
        for (int index = 0; index < method.Instructions.Length; index++)
        {
            AddEdges(graph, method, index);
        }

        AddStateMachineEdge(graph, method);
    }

    private void AddEdges(CallGraph graph, DecodedMethod method, int index)
    {
        ILInstruction instruction = method.Instructions[index];
        switch (instruction.Code)
        {
            case ILOpCode.Call:
            case ILOpCode.Callvirt:
                AddCallEdges(graph, method, index);
                break;
            case ILOpCode.Newobj:
                AddConstructorEdges(graph, method, index);
                break;
            case ILOpCode.Ldftn:
            case ILOpCode.Ldvirtftn:
                AddDelegateEdges(graph, method, instruction);
                break;
            case ILOpCode.Ldsfld:
            case ILOpCode.Ldsflda:
            case ILOpCode.Stsfld:
                AddStaticFieldEdge(graph, method, instruction);
                break;
        }
    }

    private void AddCallEdges(CallGraph graph, DecodedMethod method, int index)
    {
        ILInstruction call = method.Instructions[index];
        MethodTarget target = _members.ResolveMethod(method.Module, call.TokenHandle, method.Generics);
        if (InScope(target.Definition) is MethodDefinitionRef direct)
        {
            graph.Add(method.Method, direct, EdgeKind.Direct);
            AddStaticInitEdge(graph, method, direct.DeclaringType, IsStatic(direct));
        }
        else
        {
            _externalCalls.OnExternalCall(graph, method, index, target);
        }

        if (call.Code == ILOpCode.Callvirt)
        {
            foreach (MethodDefinitionRef implementation in _dispatch.Implementations(target, method.ConstrainedTypeAt(index)))
            {
                graph.Add(method.Method, implementation, EdgeKind.VirtualDispatch);
            }
        }

        AddReflectionEdges(graph, method, target);
    }

    private void AddConstructorEdges(CallGraph graph, DecodedMethod method, int index)
    {
        MethodTarget constructor = _members.ResolveMethod(method.Module, method.Instructions[index].TokenHandle, method.Generics);
        if (InScope(constructor.Definition) is MethodDefinitionRef direct)
        {
            graph.Add(method.Method, direct, EdgeKind.Direct);
            AddStaticInitEdge(graph, method, direct.DeclaringType, triggers: true);
        }
        else
        {
            _externalCalls.OnExternalCall(graph, method, index, constructor);
        }
    }

    private void AddDelegateEdges(CallGraph graph, DecodedMethod method, ILInstruction instruction)
    {
        MethodTarget target = _members.ResolveMethod(method.Module, instruction.TokenHandle, method.Generics);
        if (InScope(target.Definition) is MethodDefinitionRef direct)
        {
            graph.Add(method.Method, direct, EdgeKind.ViaDelegate);
        }

        if (instruction.Code == ILOpCode.Ldvirtftn)
        {
            foreach (MethodDefinitionRef implementation in _dispatch.Implementations(target, null))
            {
                graph.Add(method.Method, implementation, EdgeKind.ViaDelegate);
            }
        }
    }

    private void AddStaticFieldEdge(CallGraph graph, DecodedMethod method, ILInstruction instruction)
    {
        FieldTarget field = _members.ResolveField(method.Module, instruction.TokenHandle, method.Generics);
        if (field.Definition is FieldDefinitionRef definition && _scanned.Contains(definition.Module))
        {
            AddStaticInitEdge(graph, method, definition.DeclaringType, triggers: true);
        }
    }

    /// <summary>Accessing a static member of another type runs that type's static constructor (once).</summary>
    private void AddStaticInitEdge(CallGraph graph, DecodedMethod method, TypeDefinitionRef type, bool triggers)
    {
        if (!triggers || !_scanned.Contains(type.Module) || type == method.Method.DeclaringType)
        {
            return;
        }

        if (StaticConstructorOf(type) is MethodDefinitionRef staticConstructor)
        {
            graph.Add(method.Method, staticConstructor, EdgeKind.StaticInit);
        }
    }

    /// <summary>
    /// The compiler moves the body of an async method or an iterator into the MoveNext method of its state machine, and
    /// names that type in an attribute on the method. The attribute holds for every builder and for coroutines.
    /// </summary>
    private static void AddStateMachineEdge(CallGraph graph, DecodedMethod method)
    {
        if (StateMachines.Of(method.Method) is not StateMachine stateMachine)
        {
            return;
        }

        MethodDefinitionRef moveNext = FindMethod(stateMachine.Type, MoveNextMethod)
            ?? throw new ScanException($"The state machine {TypeNameFormatter.MetadataName(stateMachine.Type)} in {stateMachine.Type.Module.AssemblyName} has no {MoveNextMethod} method.");
        graph.Add(method.Method, moveNext, stateMachine.Kind);
    }

    private void AddReflectionEdges(CallGraph graph, DecodedMethod method, MethodTarget target)
    {
        foreach (ReflectionEdgeRule rule in _reflectionRules)
        {
            if (target.DeclaringTypeName != rule.Type || target.Name != rule.Method || target.MethodTypeArguments.Length <= rule.TypeArgumentIndex)
            {
                continue;
            }

            TypeDefinitionRef? constructed = _types.DefinitionOf(target.MethodTypeArguments[rule.TypeArgumentIndex]);
            if (constructed is TypeDefinitionRef type && _scanned.Contains(type.Module))
            {
                foreach (MethodDefinitionRef constructor in InstanceConstructors(type))
                {
                    graph.Add(method.Method, constructor, EdgeKind.ViaReflection);
                }
            }
        }
    }

    private MethodDefinitionRef? InScope(MethodDefinitionRef? definition) =>
        definition is MethodDefinitionRef method && _scanned.Contains(method.Module) ? method : null;

    private static bool IsStatic(MethodDefinitionRef method) => (method.Definition.Attributes & MethodAttributes.Static) != 0;

    private MethodDefinitionRef? StaticConstructorOf(TypeDefinitionRef type)
    {
        if (!_staticConstructors.TryGetValue(type, out MethodDefinitionRef? constructor))
        {
            constructor = FindMethod(type, StaticConstructorName);
            _staticConstructors[type] = constructor;
        }

        return constructor;
    }

    private static MethodDefinitionRef? FindMethod(TypeDefinitionRef type, string name)
    {
        MetadataReader reader = type.Module.Reader;
        foreach (MethodDefinitionHandle handle in type.Definition.GetMethods())
        {
            if (reader.StringComparer.Equals(reader.GetMethodDefinition(handle).Name, name))
            {
                return new MethodDefinitionRef(type.Module, handle);
            }
        }

        return null;
    }

    private static IEnumerable<MethodDefinitionRef> InstanceConstructors(TypeDefinitionRef type)
    {
        MetadataReader reader = type.Module.Reader;
        return type.Definition.GetMethods()
            .Where(handle => reader.StringComparer.Equals(reader.GetMethodDefinition(handle).Name, InstanceConstructorName))
            .Select(handle => new MethodDefinitionRef(type.Module, handle));
    }
}

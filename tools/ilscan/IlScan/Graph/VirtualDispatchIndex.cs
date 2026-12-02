using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using IlScan.Analysis;
using IlScan.Metadata;

namespace IlScan.Graph;

/// <summary>
/// Class-hierarchy analysis over the scanned assemblies: for a virtual or interface method, finds every
/// override or implementation defined in a scanned assembly (matched by name, signature and type hierarchy,
/// plus explicit MethodImpl entries).
/// </summary>
public sealed class VirtualDispatchIndex
{
    private static readonly IReadOnlyList<MethodDefinitionRef> None = [];

    private readonly IReadOnlySet<AssemblyModule> _scanned;
    private readonly TypeKindResolver _types;
    private readonly MemberResolver _members;
    private readonly Dictionary<TypeDefinitionRef, List<TypeDefinitionRef>> _scannedTypesByAncestor = new();
    private readonly Dictionary<MethodDefinitionRef, IReadOnlyList<MethodDefinitionRef>> _unconstrainedCache = new();

    private VirtualDispatchIndex(IReadOnlySet<AssemblyModule> scanned, TypeKindResolver types, MemberResolver members)
    {
        _scanned = scanned;
        _types = types;
        _members = members;
    }

    /// <summary>Indexes the types of <paramref name="modules"/>, in the given order.</summary>
    public static VirtualDispatchIndex Build(IReadOnlyList<AssemblyModule> modules, TypeKindResolver types, MemberResolver members)
    {
        var index = new VirtualDispatchIndex(modules.ToHashSet(), types, members);
        foreach (AssemblyModule module in modules)
        {
            foreach (TypeDefinitionHandle handle in module.Reader.TypeDefinitions)
            {
                var type = new TypeDefinitionRef(module, handle);
                if (!TypeKindResolver.IsInterface(type))
                {
                    index.IndexAncestors(type);
                }
            }
        }

        return index;
    }

    /// <summary>True when a call to <paramref name="declared"/> through callvirt can reach an override or an implementation.</summary>
    public static bool IsDispatched(MethodDefinitionRef declared)
    {
        MethodAttributes attributes = declared.Definition.Attributes;
        if (TypeKindResolver.IsInterface(declared.DeclaringType))
        {
            return (attributes & MethodAttributes.Static) == 0;
        }

        bool isVirtual = (attributes & MethodAttributes.Virtual) != 0;
        bool isSealed = (attributes & MethodAttributes.Final) != 0 && (attributes & MethodAttributes.Abstract) == 0;
        return isVirtual && !isSealed;
    }

    /// <summary>
    /// Overrides/implementations of <paramref name="target"/> in the scanned assemblies. When the call has a
    /// <c>constrained.</c> prefix with a known type, only that type (and its subtypes, for classes) is considered.
    /// </summary>
    public IReadOnlyList<MethodDefinitionRef> Implementations(MethodTarget target, TypeShape? constrainedType)
    {
        if (target.Definition is not MethodDefinitionRef declared || !IsDispatched(declared))
        {
            return None;
        }

        if (constrainedType is null or GenericParameterShape)
        {
            if (!_unconstrainedCache.TryGetValue(declared, out IReadOnlyList<MethodDefinitionRef>? cached))
            {
                cached = FindImplementations(declared, CandidatesFor(declared.DeclaringType));
                _unconstrainedCache[declared] = cached;
            }

            return cached;
        }

        TypeDefinitionRef? constrained = _types.DefinitionOf(constrainedType);
        return constrained is null || !_scanned.Contains(constrained.Value.Module)
            ? None
            : FindImplementations(declared, ConstrainedCandidates(declared.DeclaringType, constrained.Value));
    }

    /// <summary>
    /// The method that a call, callvirt, newobj, ldftn or ldvirtftn at <paramref name="index"/> runs, in any assembly, or
    /// null when the IL leaves it to virtual dispatch. A callvirt runs <paramref name="declared"/> itself when the method
    /// cannot be overridden or its type is sealed, and the implementation on the type of a <c>constrained.</c> prefix.
    /// </summary>
    public MethodDefinitionRef? ExactTargetOf(DecodedMethod caller, int index, MethodDefinitionRef declared)
    {
        if (caller.Instructions[index].Code != ILOpCode.Callvirt || !IsDispatched(declared))
        {
            return declared;
        }

        TypeShape? constrained = caller.ConstrainedTypeAt(index);
        if (constrained is not null and not GenericParameterShape)
        {
            return _types.DefinitionOf(constrained) is TypeDefinitionRef type ? ResolveOn(type, declared) : null;
        }

        return (declared.DeclaringType.Definition.Attributes & TypeAttributes.Sealed) != 0 ? declared : null;
    }

    /// <summary>
    /// The method that a call to <paramref name="declared"/> runs on an object of exactly <paramref name="type"/>, in any
    /// assembly: an explicit implementation, else the nearest matching method on the type or its base types.
    /// </summary>
    public MethodDefinitionRef? ResolveOn(TypeDefinitionRef type, MethodDefinitionRef declared)
    {
        LooseSignature wanted = LooseSignature.Of(declared);
        string name = declared.Module.Reader.GetString(declared.Definition.Name);
        bool interfaceMethod = TypeKindResolver.IsInterface(declared.DeclaringType);
        foreach (TypeDefinitionRef current in _types.BaseChain(type).Prepend(type))
        {
            if (ExplicitImplementation(current, declared) is MethodDefinitionRef explicitImplementation)
            {
                return explicitImplementation;
            }

            if (current == declared.DeclaringType)
            {
                return declared;
            }

            if (MatchingMethod(current, name, wanted, interfaceMethod) is MethodDefinitionRef implicitImplementation)
            {
                return implicitImplementation;
            }
        }

        return null;
    }

    private void IndexAncestors(TypeDefinitionRef type)
    {
        foreach (TypeDefinitionRef ancestor in _types.BaseChain(type).Concat(AllInterfaces(type)))
        {
            if (!_scannedTypesByAncestor.TryGetValue(ancestor, out List<TypeDefinitionRef>? list))
            {
                list = new List<TypeDefinitionRef>();
                _scannedTypesByAncestor[ancestor] = list;
            }

            list.Add(type);
        }
    }

    private HashSet<TypeDefinitionRef> AllInterfaces(TypeDefinitionRef type)
    {
        var interfaces = new HashSet<TypeDefinitionRef>();
        foreach (TypeDefinitionRef current in _types.BaseChain(type).Prepend(type))
        {
            foreach (InterfaceImplementationHandle handle in current.Definition.GetInterfaceImplementations())
            {
                InterfaceImplementation implementation = current.Module.Reader.GetInterfaceImplementation(handle);
                AddInterfaceClosure(_types.ResolveTypeHandle(current.Module, implementation.Interface), interfaces);
            }
        }

        return interfaces;
    }

    private void AddInterfaceClosure(TypeDefinitionRef interfaceType, HashSet<TypeDefinitionRef> interfaces)
    {
        if (!interfaces.Add(interfaceType))
        {
            return;
        }

        foreach (InterfaceImplementationHandle handle in interfaceType.Definition.GetInterfaceImplementations())
        {
            InterfaceImplementation implementation = interfaceType.Module.Reader.GetInterfaceImplementation(handle);
            AddInterfaceClosure(_types.ResolveTypeHandle(interfaceType.Module, implementation.Interface), interfaces);
        }
    }

    private IEnumerable<TypeDefinitionRef> CandidatesFor(TypeDefinitionRef declaringType) =>
        _scannedTypesByAncestor.TryGetValue(declaringType, out List<TypeDefinitionRef>? list) ? list : [];

    private IEnumerable<TypeDefinitionRef> ConstrainedCandidates(TypeDefinitionRef declaringType, TypeDefinitionRef constrained)
    {
        var allowed = new HashSet<TypeDefinitionRef>(CandidatesFor(declaringType));
        IEnumerable<TypeDefinitionRef> constrainedFamily = _types.IsValueType(constrained)
            ? [constrained]
            : CandidatesFor(constrained).Prepend(constrained);
        return constrainedFamily.Where(allowed.Contains);
    }

    private IReadOnlyList<MethodDefinitionRef> FindImplementations(MethodDefinitionRef declared, IEnumerable<TypeDefinitionRef> candidates)
    {
        var found = new List<MethodDefinitionRef>();
        var seen = new HashSet<MethodDefinitionRef>();
        LooseSignature wanted = LooseSignature.Of(declared);
        string name = declared.Module.Reader.GetString(declared.Definition.Name);
        bool interfaceMethod = TypeKindResolver.IsInterface(declared.DeclaringType);
        foreach (TypeDefinitionRef candidate in candidates)
        {
            MethodDefinitionRef? implementation = ExplicitImplementation(candidate, declared)
                ?? ImplicitImplementation(candidate, name, wanted, interfaceMethod);
            if (implementation is MethodDefinitionRef method && method != declared && seen.Add(method))
            {
                found.Add(method);
            }
        }

        return found;
    }

    private MethodDefinitionRef? ExplicitImplementation(TypeDefinitionRef candidate, MethodDefinitionRef declared)
    {
        MetadataReader reader = candidate.Module.Reader;
        foreach (MethodImplementationHandle handle in candidate.Definition.GetMethodImplementations())
        {
            MethodImplementation implementation = reader.GetMethodImplementation(handle);
            if (implementation.MethodBody.Kind != HandleKind.MethodDefinition)
            {
                continue;
            }

            MethodTarget declaration = _members.ResolveMethod(candidate.Module, implementation.MethodDeclaration, ShapeGenericContext.Positional);
            if (declaration.Definition == declared)
            {
                return new MethodDefinitionRef(candidate.Module, (MethodDefinitionHandle)implementation.MethodBody);
            }
        }

        return null;
    }

    /// <summary>A same-named virtual method with a compatible signature on the candidate or, for interfaces, its scanned base classes.</summary>
    private MethodDefinitionRef? ImplicitImplementation(TypeDefinitionRef candidate, string name, LooseSignature wanted, bool interfaceMethod)
    {
        IEnumerable<TypeDefinitionRef> searchOrder = interfaceMethod
            ? _types.BaseChain(candidate).Prepend(candidate).Where(type => _scanned.Contains(type.Module))
            : [candidate];
        foreach (TypeDefinitionRef type in searchOrder)
        {
            if (MatchingMethod(type, name, wanted, interfaceMethod) is MethodDefinitionRef match)
            {
                return match;
            }
        }

        return null;
    }

    private static MethodDefinitionRef? MatchingMethod(TypeDefinitionRef type, string name, LooseSignature wanted, bool interfaceMethod)
    {
        MetadataReader reader = type.Module.Reader;
        foreach (MethodDefinitionHandle handle in type.Definition.GetMethods())
        {
            MethodDefinition method = reader.GetMethodDefinition(handle);
            var candidate = new MethodDefinitionRef(type.Module, handle);
            if (reader.StringComparer.Equals(method.Name, name)
                && IsImplementationCandidate(method.Attributes, interfaceMethod)
                && wanted.IsCompatibleWith(LooseSignature.Of(candidate)))
            {
                return candidate;
            }
        }

        return null;
    }

    private static bool IsImplementationCandidate(MethodAttributes attributes, bool interfaceMethod)
    {
        bool isVirtual = (attributes & MethodAttributes.Virtual) != 0;
        bool isNewSlot = (attributes & MethodAttributes.NewSlot) != 0;
        return interfaceMethod ? isVirtual : isVirtual && !isNewSlot;
    }
}

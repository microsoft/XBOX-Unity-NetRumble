using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection.Metadata;

namespace IlScan.Metadata;

/// <summary>Resolves method and field tokens of a module into <see cref="MethodTarget"/> and <see cref="FieldTarget"/>.</summary>
public sealed class MemberResolver
{
    private readonly TypeKindResolver _types;
    private readonly Dictionary<(AssemblyModule Module, MemberReferenceHandle Handle), MethodDefinitionRef?> _methodDefinitions = new();

    public MemberResolver(TypeKindResolver types) => _types = types;

    /// <summary>Generic context that names the type and method generic parameters of <paramref name="method"/>.</summary>
    public static ShapeGenericContext NamesContext(MethodDefinitionRef method)
    {
        MetadataReader reader = method.Module.Reader;
        return ShapeGenericContext.WithNames(
            ParameterNames(reader, method.DeclaringType.Definition.GetGenericParameters()),
            ParameterNames(reader, method.Definition.GetGenericParameters()));
    }

    public MethodTarget Describe(MethodDefinitionRef method) => FromDefinition(method, ImmutableArray<TypeShape>.Empty);

    public MethodTarget ResolveMethod(AssemblyModule module, EntityHandle handle, ShapeGenericContext callerContext) => handle.Kind switch
    {
        HandleKind.MethodDefinition => FromDefinition(new MethodDefinitionRef(module, (MethodDefinitionHandle)handle), ImmutableArray<TypeShape>.Empty),
        HandleKind.MemberReference => FromReference(module, (MemberReferenceHandle)handle, callerContext, ImmutableArray<TypeShape>.Empty),
        HandleKind.MethodSpecification => FromSpecification(module, (MethodSpecificationHandle)handle, callerContext),
        _ => throw new ScanException($"Token kind {handle.Kind} in '{module.AssemblyName}' is not a method."),
    };

    public FieldTarget ResolveField(AssemblyModule module, EntityHandle handle, ShapeGenericContext callerContext) => handle.Kind switch
    {
        HandleKind.FieldDefinition => FromFieldDefinition(new FieldDefinitionRef(module, (FieldDefinitionHandle)handle)),
        HandleKind.MemberReference => FromFieldReference(module, (MemberReferenceHandle)handle, callerContext),
        _ => throw new ScanException($"Token kind {handle.Kind} in '{module.AssemblyName}' is not a field."),
    };

    private MethodTarget FromDefinition(MethodDefinitionRef method, ImmutableArray<TypeShape> methodArguments)
    {
        ShapeGenericContext context = methodArguments.IsEmpty
            ? NamesContext(method)
            : NamesContext(method).WithMethodArguments(methodArguments);
        MethodDefinition definition = method.Definition;
        TypeDefinitionRef declaring = method.DeclaringType;
        return new MethodTarget(
            new NamedShape(method.Module, declaring.Handle),
            TypeNameFormatter.MetadataName(declaring),
            method.Module.Reader.GetString(definition.Name),
            definition.DecodeSignature(method.Module.Shapes, context),
            methodArguments,
            method);
    }

    private MethodTarget FromReference(
        AssemblyModule module,
        MemberReferenceHandle handle,
        ShapeGenericContext callerContext,
        ImmutableArray<TypeShape> methodArguments)
    {
        MemberReference reference = module.Reader.GetMemberReference(handle);
        TypeShape parent = ParentShape(module, reference.Parent, callerContext);
        ImmutableArray<TypeShape> typeArguments = parent is GenericInstanceShape generic ? generic.Arguments : ImmutableArray<TypeShape>.Empty;
        ShapeGenericContext context = ShapeGenericContext.WithArguments(typeArguments, methodArguments);
        return new MethodTarget(
            parent,
            DeclaringName(parent),
            module.Reader.GetString(reference.Name),
            reference.DecodeMethodSignature(module.Shapes, context),
            methodArguments,
            FindMethodDefinition(module, handle, parent));
    }

    private MethodTarget FromSpecification(AssemblyModule module, MethodSpecificationHandle handle, ShapeGenericContext callerContext)
    {
        MethodSpecification specification = module.Reader.GetMethodSpecification(handle);
        ImmutableArray<TypeShape> methodArguments = specification.DecodeSignature(module.Shapes, callerContext);
        return specification.Method.Kind == HandleKind.MethodDefinition
            ? FromDefinition(new MethodDefinitionRef(module, (MethodDefinitionHandle)specification.Method), methodArguments)
            : FromReference(module, (MemberReferenceHandle)specification.Method, callerContext, methodArguments);
    }

    private static FieldTarget FromFieldDefinition(FieldDefinitionRef field)
    {
        FieldDefinition definition = field.Definition;
        return new FieldTarget(
            new NamedShape(field.Module, field.DeclaringType.Handle),
            field.Module.Reader.GetString(definition.Name),
            definition.DecodeSignature(field.Module.Shapes, ShapeGenericContext.Positional),
            field);
    }

    private FieldTarget FromFieldReference(AssemblyModule module, MemberReferenceHandle handle, ShapeGenericContext callerContext)
    {
        MemberReference reference = module.Reader.GetMemberReference(handle);
        TypeShape parent = ParentShape(module, reference.Parent, callerContext);
        ImmutableArray<TypeShape> typeArguments = parent is GenericInstanceShape generic ? generic.Arguments : ImmutableArray<TypeShape>.Empty;
        string name = module.Reader.GetString(reference.Name);
        return new FieldTarget(
            parent,
            name,
            reference.DecodeFieldSignature(module.Shapes, ShapeGenericContext.WithArguments(typeArguments, ImmutableArray<TypeShape>.Empty)),
            FindFieldDefinition(parent, name));
    }

    private TypeShape ParentShape(AssemblyModule module, EntityHandle parent, ShapeGenericContext callerContext) => parent.Kind switch
    {
        HandleKind.TypeDefinition or HandleKind.TypeReference or HandleKind.TypeSpecification => module.Shapes.FromTypeHandle(parent, callerContext),
        HandleKind.MethodDefinition => new NamedShape(module, module.Reader.GetMethodDefinition((MethodDefinitionHandle)parent).GetDeclaringType()),
        _ => throw new ScanException($"Unsupported member reference parent kind {parent.Kind} in '{module.AssemblyName}'."),
    };

    private static string DeclaringName(TypeShape parent) => parent switch
    {
        NamedShape named => TypeNameFormatter.MetadataName(named),
        GenericInstanceShape generic => TypeNameFormatter.MetadataName(generic.Definition),
        _ => TypeNameFormatter.Format(parent, NameStyle.Full),
    };

    private MethodDefinitionRef? FindMethodDefinition(AssemblyModule module, MemberReferenceHandle handle, TypeShape parent)
    {
        if (!_methodDefinitions.TryGetValue((module, handle), out MethodDefinitionRef? found))
        {
            found = SearchMethodDefinition(module, handle, parent);
            _methodDefinitions[(module, handle)] = found;
        }

        return found;
    }

    private MethodDefinitionRef? SearchMethodDefinition(AssemblyModule module, MemberReferenceHandle handle, TypeShape parent)
    {
        TypeDefinitionRef? owner = _types.DefinitionOf(parent);
        if (owner is null)
        {
            return null;
        }

        MemberReference reference = module.Reader.GetMemberReference(handle);
        string wantedKey = SignatureKey(reference.DecodeMethodSignature(module.Shapes, ShapeGenericContext.Positional));
        string name = module.Reader.GetString(reference.Name);
        for (TypeDefinitionRef? type = owner; type is not null; type = _types.BaseTypeOf(type.Value))
        {
            MethodDefinitionRef? match = FindByNameAndKey(type.Value, name, wantedKey);
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    private static MethodDefinitionRef? FindByNameAndKey(TypeDefinitionRef type, string name, string wantedKey)
    {
        MetadataReader reader = type.Module.Reader;
        foreach (MethodDefinitionHandle candidate in type.Definition.GetMethods())
        {
            MethodDefinition definition = reader.GetMethodDefinition(candidate);
            if (reader.StringComparer.Equals(definition.Name, name)
                && SignatureKey(definition.DecodeSignature(type.Module.Shapes, ShapeGenericContext.Positional)) == wantedKey)
            {
                return new MethodDefinitionRef(type.Module, candidate);
            }
        }

        return null;
    }

    private FieldDefinitionRef? FindFieldDefinition(TypeShape parent, string name)
    {
        TypeDefinitionRef? owner = _types.DefinitionOf(parent);
        if (owner is null)
        {
            return null;
        }

        MetadataReader reader = owner.Value.Module.Reader;
        foreach (FieldDefinitionHandle candidate in owner.Value.Definition.GetFields())
        {
            if (reader.StringComparer.Equals(reader.GetFieldDefinition(candidate).Name, name))
            {
                return new FieldDefinitionRef(owner.Value.Module, candidate);
            }
        }

        return null;
    }

    /// <summary>Overload identity: instance/static, generic arity, return type and parameter types (positional generics).</summary>
    public static string SignatureKey(MethodSignature<TypeShape> signature) =>
        (signature.Header.IsInstance ? "instance" : "static")
        + "|" + signature.GenericParameterCount
        + "|" + TypeNameFormatter.Format(signature.ReturnType, NameStyle.Full)
        + "|" + string.Join(",", signature.ParameterTypes.Select(parameter => TypeNameFormatter.Format(parameter, NameStyle.Full)));

    private static ImmutableArray<string> ParameterNames(MetadataReader reader, GenericParameterHandleCollection parameters) =>
        parameters.Select(handle => reader.GetString(reader.GetGenericParameter(handle).Name)).ToImmutableArray();
}

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;

namespace IlScan.Metadata;

/// <summary>
/// Answers structural questions about types (value type, delegate, interface, base chain) by reading
/// the defining assembly's metadata. Never decides by name alone.
/// </summary>
public sealed class TypeKindResolver
{
    private const string ValueTypeName = "System.ValueType";
    private const string EnumName = "System.Enum";
    private const string MulticastDelegateName = "System.MulticastDelegate";
    private const string DisplayClassPrefix = "<>c__DisplayClass";
    private const string SystemNamespace = "System";
    private const string ObjectTypeName = "Object";

    private readonly AssemblyCatalog _catalog;
    private readonly Dictionary<TypeDefinitionRef, bool> _valueTypes = new();
    private readonly Dictionary<TypeDefinitionRef, bool> _delegates = new();
    private readonly Dictionary<TypeDefinitionRef, TypeDefinitionRef?> _baseTypes = new();
    private AssemblyModule? _coreLibrary;

    public TypeKindResolver(AssemblyCatalog catalog) => _catalog = catalog;

    public TypeDefinitionRef Resolve(NamedShape named) =>
        _catalog.ResolveType(named.Module, named.Handle)
        ?? throw new ScanException(
            $"Cannot resolve type '{TypeNameFormatter.MetadataName(named)}' referenced from '{named.Module.AssemblyName}'. "
            + "Add the defining assembly to the reference list.");

    /// <summary>Definition of a named, generic-instance or primitive shape; null for arrays, pointers and generic parameters.</summary>
    public TypeDefinitionRef? DefinitionOf(TypeShape shape) => shape switch
    {
        NamedShape named => Resolve(named),
        GenericInstanceShape generic => Resolve(generic.Definition),
        PrimitiveShape primitive => ResolvePrimitive(primitive.Code),
        _ => null,
    };

    /// <summary>
    /// Whether two shapes are the same type: the same definition (its assembly and handle, so equal names from different
    /// assemblies differ), the same type arguments, the same array, pointer and byref shapes, and the same generic parameter
    /// (kind, position and name; a caller's own parameters are named and a called method's are positional). A function
    /// pointer shape keeps no signature, so two function pointers always match. The answer is unresolved, and nothing
    /// throws, when it needs a type that the catalog cannot resolve; it then names that comparison.
    /// </summary>
    public MetadataAnswer IsSameType(TypeShape left, TypeShape right) => (left, right) switch
    {
        (PrimitiveShape a, PrimitiveShape b) => MetadataAnswer.Of(a.Code == b.Code),
        (NamedShape or PrimitiveShape, NamedShape or PrimitiveShape) => IsSameDefinition(left, right),
        (GenericInstanceShape a, GenericInstanceShape b) => MetadataAnswer.All(InstanceParts(a, b)),
        (SZArrayShape a, SZArrayShape b) => IsSameType(a.Element, b.Element),
        (MultiDimArrayShape a, MultiDimArrayShape b) => a.Rank == b.Rank ? IsSameType(a.Element, b.Element) : MetadataAnswer.No,
        (PointerShape a, PointerShape b) => IsSameType(a.Element, b.Element),
        (ByRefShape a, ByRefShape b) => IsSameType(a.Element, b.Element),
        (FunctionPointerShape, FunctionPointerShape) => MetadataAnswer.Yes,
        (GenericParameterShape a, GenericParameterShape b) => MetadataAnswer.Of(a == b),
        _ => MetadataAnswer.No,
    };

    public MetadataAnswer AreSameTypes(ImmutableArray<TypeShape> left, ImmutableArray<TypeShape> right) =>
        left.Length == right.Length ? MetadataAnswer.All(left.Zip(right, IsSameType)) : MetadataAnswer.No;

    public bool IsValueType(TypeShape shape) => shape switch
    {
        PrimitiveShape primitive => primitive.Code is not (PrimitiveTypeCode.String or PrimitiveTypeCode.Object),
        NamedShape or GenericInstanceShape => IsValueType(DefinitionOf(shape)!.Value),
        PointerShape or FunctionPointerShape => true,
        GenericParameterShape => throw new InvalidOperationException("A generic parameter has no fixed value-type status."),
        _ => false,
    };

    public bool IsValueType(TypeDefinitionRef type)
    {
        if (!_valueTypes.TryGetValue(type, out bool isValueType))
        {
            isValueType = ComputeIsValueType(type);
            _valueTypes[type] = isValueType;
        }

        return isValueType;
    }

    public bool IsDelegate(TypeDefinitionRef type)
    {
        if (!_delegates.TryGetValue(type, out bool isDelegate))
        {
            isDelegate = ComputeIsDelegate(type);
            _delegates[type] = isDelegate;
        }

        return isDelegate;
    }

    public static bool IsInterface(TypeDefinitionRef type) =>
        (type.Definition.Attributes & TypeAttributes.Interface) != 0;

    public static bool IsClosure(TypeDefinitionRef type) =>
        type.Module.Reader.GetString(type.Definition.Name).StartsWith(DisplayClassPrefix, StringComparison.Ordinal);

    public TypeDefinitionRef? BaseTypeOf(TypeDefinitionRef type)
    {
        if (!_baseTypes.TryGetValue(type, out TypeDefinitionRef? baseType))
        {
            baseType = ComputeBaseType(type);
            _baseTypes[type] = baseType;
        }

        return baseType;
    }

    /// <summary>Base types of <paramref name="type"/>, nearest first, excluding the type itself.</summary>
    public IEnumerable<TypeDefinitionRef> BaseChain(TypeDefinitionRef type)
    {
        for (TypeDefinitionRef? current = BaseTypeOf(type); current is not null; current = BaseTypeOf(current.Value))
        {
            yield return current.Value;
        }
    }

    /// <summary>Resolves an InterfaceImpl/BaseType handle (TypeDef, TypeRef or TypeSpec) of <paramref name="module"/>.</summary>
    public TypeDefinitionRef ResolveTypeHandle(AssemblyModule module, EntityHandle handle)
    {
        TypeShape shape = module.Shapes.FromTypeHandle(handle, ShapeGenericContext.Positional);
        return DefinitionOf(shape)
            ?? throw new ScanException($"Type handle in '{module.AssemblyName}' does not name a class or interface.");
    }

    private IEnumerable<MetadataAnswer> InstanceParts(GenericInstanceShape left, GenericInstanceShape right)
    {
        yield return IsSameDefinition(left.Definition, right.Definition);
        yield return AreSameTypes(left.Arguments, right.Arguments);
    }

    /// <summary>
    /// Two named or primitive types, by the first test that decides: (a) the identical reference or primitive; the names,
    /// which references and forwarders keep; two definitions; (b) two references through the same scope; and last
    /// (c) the definitions that the catalog resolves. A forwarder can lead two different scopes to one type, so only
    /// (c) needs the defining assemblies.
    /// </summary>
    private MetadataAnswer IsSameDefinition(TypeShape left, TypeShape right)
    {
        if (left == right)
        {
            return MetadataAnswer.Yes;
        }

        if (DefinitionName(left) != DefinitionName(right) || (IsDefinition(left) && IsDefinition(right)))
        {
            return MetadataAnswer.No;
        }

        if (left is NamedShape leftNamed && right is NamedShape rightNamed && IsSameScope(leftNamed, rightNamed))
        {
            return MetadataAnswer.Yes;
        }

        return TryResolve(left) is TypeDefinitionRef leftType && TryResolve(right) is TypeDefinitionRef rightType
            ? MetadataAnswer.Of(leftType == rightType)
            : MetadataAnswer.UnresolvedBy(new UnresolvedComparison(left, right));
    }

    private static string DefinitionName(TypeShape shape) => shape switch
    {
        NamedShape named => TypeNameFormatter.MetadataName(named),
        PrimitiveShape primitive => SystemNamespace + "." + TypeNameFormatter.PrimitiveTypeName(primitive.Code),
        _ => throw new ArgumentException($"{shape.GetType().Name} has no type definition.", nameof(shape)),
    };

    private static bool IsDefinition(TypeShape shape) => shape is NamedShape { Handle.Kind: HandleKind.TypeDefinition };

    /// <summary>The definition of a named or primitive shape, or null when the catalog cannot resolve it.</summary>
    private TypeDefinitionRef? TryResolve(TypeShape shape) => shape switch
    {
        NamedShape named => _catalog.ResolveType(named.Module, named.Handle),
        PrimitiveShape primitive => ResolvePrimitive(primitive.Code),
        _ => throw new ArgumentException($"{shape.GetType().Name} has no type definition.", nameof(shape)),
    };

    /// <summary>
    /// Two type references with the same name name the same type when their outermost scopes are the same: the same
    /// assembly identity (name, version, culture, and public key or token), or the same module.
    /// </summary>
    private static bool IsSameScope(NamedShape left, NamedShape right)
    {
        if (left.Handle.Kind != HandleKind.TypeReference || right.Handle.Kind != HandleKind.TypeReference)
        {
            return false;
        }

        MetadataReader leftReader = left.Module.Reader;
        MetadataReader rightReader = right.Module.Reader;
        EntityHandle leftScope = TypeReferenceScope.Outermost(leftReader, (TypeReferenceHandle)left.Handle);
        EntityHandle rightScope = TypeReferenceScope.Outermost(rightReader, (TypeReferenceHandle)right.Handle);
        return (leftScope.Kind, rightScope.Kind) switch
        {
            (HandleKind.AssemblyReference, HandleKind.AssemblyReference) => IsSameAssembly(
                leftReader, leftReader.GetAssemblyReference((AssemblyReferenceHandle)leftScope),
                rightReader, rightReader.GetAssemblyReference((AssemblyReferenceHandle)rightScope)),
            (HandleKind.ModuleDefinition, HandleKind.ModuleDefinition) => left.Module == right.Module,
            _ => false,
        };
    }

    /// <summary>
    /// The same assembly identity. A full public key and a token compare only in the same form, so a key against its own
    /// token is not the same scope here, and the comparison resolves the two types instead.
    /// </summary>
    private static bool IsSameAssembly(MetadataReader leftReader, AssemblyReference left, MetadataReader rightReader, AssemblyReference right) =>
        string.Equals(leftReader.GetString(left.Name), rightReader.GetString(right.Name), StringComparison.OrdinalIgnoreCase)
        && left.Version == right.Version
        && string.Equals(leftReader.GetString(left.Culture), rightReader.GetString(right.Culture), StringComparison.OrdinalIgnoreCase)
        && (left.Flags & AssemblyFlags.PublicKey) == (right.Flags & AssemblyFlags.PublicKey)
        && leftReader.GetBlobContent(left.PublicKeyOrToken).AsSpan().SequenceEqual(rightReader.GetBlobContent(right.PublicKeyOrToken).AsSpan());

    private bool ComputeIsValueType(TypeDefinitionRef type)
    {
        TypeDefinitionRef? baseType = BaseTypeOf(type);
        if (baseType is null)
        {
            return false;
        }

        string baseName = TypeNameFormatter.MetadataName(baseType.Value);
        return baseName == EnumName
            || (baseName == ValueTypeName && TypeNameFormatter.MetadataName(type) != EnumName);
    }

    private bool ComputeIsDelegate(TypeDefinitionRef type)
    {
        foreach (TypeDefinitionRef ancestor in BaseChain(type))
        {
            if (TypeNameFormatter.MetadataName(ancestor) == MulticastDelegateName)
            {
                return true;
            }
        }

        return false;
    }

    private TypeDefinitionRef? ComputeBaseType(TypeDefinitionRef type)
    {
        EntityHandle baseHandle = type.Definition.BaseType;
        return baseHandle.IsNil ? null : ResolveTypeHandle(type.Module, baseHandle);
    }

    private TypeDefinitionRef ResolvePrimitive(PrimitiveTypeCode code)
    {
        AssemblyModule coreLibrary = _coreLibrary ??= FindCoreLibrary();
        string name = TypeNameFormatter.PrimitiveTypeName(code);
        return coreLibrary.TryGetTopLevelType(SystemNamespace, name, out TypeDefinitionHandle handle)
            ? new TypeDefinitionRef(coreLibrary, handle)
            : throw new ScanException($"Core library '{coreLibrary.AssemblyName}' does not define System.{name}.");
    }

    /// <summary>
    /// The reference assembly that defines System.Object itself (the root type with no base type). A catalog with a
    /// class library loads assemblies on first use, so the core library may not be loaded yet; then the scanned
    /// assemblies' own references to System.Object lead to it.
    /// </summary>
    private AssemblyModule FindCoreLibrary()
    {
        foreach (AssemblyModule module in _catalog.Modules)
        {
            if (!_catalog.IsScanned(module) && DefinesRootObject(module))
            {
                return module;
            }
        }

        foreach (AssemblyModule scanned in _catalog.Scanned)
        {
            MetadataReader reader = scanned.Reader;
            foreach (TypeReferenceHandle handle in reader.TypeReferences)
            {
                TypeReference reference = reader.GetTypeReference(handle);
                if (reader.StringComparer.Equals(reference.Namespace, SystemNamespace) && reader.StringComparer.Equals(reference.Name, ObjectTypeName)
                    && _catalog.ResolveType(scanned, handle) is TypeDefinitionRef resolved && DefinesRootObject(resolved.Module))
                {
                    return resolved.Module;
                }
            }
        }

        throw new ScanException("No reference assembly defines System.Object. Add netstandard.dll to the reference list.");
    }

    private static bool DefinesRootObject(AssemblyModule module) =>
        module.TryGetTopLevelType(SystemNamespace, ObjectTypeName, out TypeDefinitionHandle handle)
        && module.Reader.GetTypeDefinition(handle).BaseType.IsNil;
}

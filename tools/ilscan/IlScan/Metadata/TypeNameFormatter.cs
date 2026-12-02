using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Metadata;

namespace IlScan.Metadata;

public enum NameStyle
{
    /// <summary>Namespace-qualified names, for CSV and listings.</summary>
    Full,

    /// <summary>Names without namespaces, for call chains and tables.</summary>
    Short,
}

/// <summary>Formats <see cref="TypeShape"/> trees as readable, C#-like type names.</summary>
public static class TypeNameFormatter
{
    private const char NestedSeparator = '/';
    private const char ArityMarker = '`';

    private static readonly Dictionary<PrimitiveTypeCode, string> PrimitiveNames = new()
    {
        [PrimitiveTypeCode.Boolean] = "Boolean",
        [PrimitiveTypeCode.Byte] = "Byte",
        [PrimitiveTypeCode.Char] = "Char",
        [PrimitiveTypeCode.Double] = "Double",
        [PrimitiveTypeCode.Int16] = "Int16",
        [PrimitiveTypeCode.Int32] = "Int32",
        [PrimitiveTypeCode.Int64] = "Int64",
        [PrimitiveTypeCode.IntPtr] = "IntPtr",
        [PrimitiveTypeCode.Object] = "Object",
        [PrimitiveTypeCode.SByte] = "SByte",
        [PrimitiveTypeCode.Single] = "Single",
        [PrimitiveTypeCode.String] = "String",
        [PrimitiveTypeCode.TypedReference] = "TypedReference",
        [PrimitiveTypeCode.UInt16] = "UInt16",
        [PrimitiveTypeCode.UInt32] = "UInt32",
        [PrimitiveTypeCode.UInt64] = "UInt64",
        [PrimitiveTypeCode.UIntPtr] = "UIntPtr",
        [PrimitiveTypeCode.Void] = "Void",
    };

    public static string Format(TypeShape shape, NameStyle style) => shape switch
    {
        PrimitiveShape primitive => FormatPrimitive(primitive.Code, style),
        NamedShape named => FormatNamed(named, style, appendParameterNames: true),
        GenericInstanceShape generic => FormatNamed(generic.Definition, style, appendParameterNames: false)
            + "<" + string.Join(",", generic.Arguments.Select(argument => Format(argument, style))) + ">",
        SZArrayShape array => Format(array.Element, style) + "[]",
        MultiDimArrayShape array => Format(array.Element, style) + "[" + new string(',', array.Rank - 1) + "]",
        PointerShape pointer => Format(pointer.Element, style) + "*",
        ByRefShape byRef => Format(byRef.Element, style) + "&",
        FunctionPointerShape => "method*",
        GenericParameterShape parameter => parameter.Name ?? ((parameter.IsMethodParameter ? "!!" : "!") + parameter.Index),
        _ => throw new ArgumentOutOfRangeException(nameof(shape), shape.GetType().Name, "Unknown type shape."),
    };

    /// <summary>Exact metadata name, for example "System.Collections.Generic.Dictionary`2/KeyCollection".</summary>
    public static string MetadataName(NamedShape named)
    {
        (string ns, IReadOnlyList<string> chain) = NameParts(named);
        string nested = string.Join(NestedSeparator, chain);
        return ns.Length == 0 ? nested : ns + "." + nested;
    }

    public static string MetadataName(TypeDefinitionRef type) => MetadataName(new NamedShape(type.Module, type.Handle));

    /// <summary>
    /// The metadata name with the assembly that a type reference names, or that defines the type, as ildasm writes it:
    /// "[ProbeA]SameName.Payload". Other shapes, such as primitives, keep their full <see cref="Format"/> name.
    /// </summary>
    public static string ScopedName(TypeShape shape) =>
        shape is NamedShape named ? "[" + ScopeAssemblyName(named) + "]" + MetadataName(named) : Format(shape, NameStyle.Full);

    public static string StripArity(string metadataName)
    {
        int marker = metadataName.LastIndexOf(ArityMarker);
        if (marker <= 0 || marker == metadataName.Length - 1)
        {
            return metadataName;
        }

        for (int i = marker + 1; i < metadataName.Length; i++)
        {
            if (!char.IsAsciiDigit(metadataName[i]))
            {
                return metadataName;
            }
        }

        return metadataName[..marker];
    }

    private static string FormatPrimitive(PrimitiveTypeCode code, NameStyle style)
    {
        string name = PrimitiveTypeName(code);
        return style == NameStyle.Full ? "System." + name : name;
    }

    /// <summary>Name of the System type that a primitive signature code stands for, without the namespace.</summary>
    public static string PrimitiveTypeName(PrimitiveTypeCode code) => PrimitiveNames[code];

    private static string FormatNamed(NamedShape named, NameStyle style, bool appendParameterNames)
    {
        (string ns, IReadOnlyList<string> chain) = NameParts(named);
        string nested = string.Join(NestedSeparator, chain.Select(StripArity));
        string name = style == NameStyle.Full && ns.Length > 0 ? ns + "." + nested : nested;
        return appendParameterNames ? name + GenericParameterSuffix(named) : name;
    }

    private static string ScopeAssemblyName(NamedShape named)
    {
        if (named.Handle.Kind != HandleKind.TypeReference)
        {
            return named.Module.AssemblyName;
        }

        MetadataReader reader = named.Module.Reader;
        EntityHandle scope = TypeReferenceScope.Outermost(reader, (TypeReferenceHandle)named.Handle);
        return scope.Kind switch
        {
            HandleKind.AssemblyReference => reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name),
            HandleKind.ModuleReference => reader.GetString(reader.GetModuleReference((ModuleReferenceHandle)scope).Name),
            _ => named.Module.AssemblyName,
        };
    }

    private static string GenericParameterSuffix(NamedShape named)
    {
        if (named.Handle.Kind != HandleKind.TypeDefinition)
        {
            return string.Empty;
        }

        MetadataReader reader = named.Module.Reader;
        GenericParameterHandleCollection parameters = reader.GetTypeDefinition((TypeDefinitionHandle)named.Handle).GetGenericParameters();
        if (parameters.Count == 0)
        {
            return string.Empty;
        }

        return "<" + string.Join(",", parameters.Select(handle => reader.GetString(reader.GetGenericParameter(handle).Name))) + ">";
    }

    private static (string Namespace, IReadOnlyList<string> Chain) NameParts(NamedShape named) => named.Handle.Kind switch
    {
        HandleKind.TypeDefinition => DefinitionNameParts(named.Module.Reader, (TypeDefinitionHandle)named.Handle),
        HandleKind.TypeReference => ReferenceNameParts(named.Module.Reader, (TypeReferenceHandle)named.Handle),
        _ => throw new ArgumentException($"Handle kind {named.Handle.Kind} is not a named type.", nameof(named)),
    };

    private static (string, IReadOnlyList<string>) DefinitionNameParts(MetadataReader reader, TypeDefinitionHandle handle)
    {
        var chain = new List<string>();
        TypeDefinition type = reader.GetTypeDefinition(handle);
        while (true)
        {
            chain.Insert(0, reader.GetString(type.Name));
            TypeDefinitionHandle declaring = type.GetDeclaringType();
            if (declaring.IsNil)
            {
                return (reader.GetString(type.Namespace), chain);
            }

            type = reader.GetTypeDefinition(declaring);
        }
    }

    private static (string, IReadOnlyList<string>) ReferenceNameParts(MetadataReader reader, TypeReferenceHandle handle)
    {
        var chain = new List<string>();
        TypeReference type = reader.GetTypeReference(handle);
        while (true)
        {
            chain.Insert(0, reader.GetString(type.Name));
            if (type.ResolutionScope.Kind != HandleKind.TypeReference)
            {
                return (reader.GetString(type.Namespace), chain);
            }

            type = reader.GetTypeReference((TypeReferenceHandle)type.ResolutionScope);
        }
    }
}

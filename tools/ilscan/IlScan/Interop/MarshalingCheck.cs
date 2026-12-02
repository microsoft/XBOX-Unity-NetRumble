using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Metadata;
using IlScan.Metadata;

namespace IlScan.Interop;

/// <summary>What a P/Invoke declaration needs from the marshaler. No problems means the call passes its arguments as they are.</summary>
public sealed record MarshalingResult(IReadOnlyList<string> Problems, bool SetLastError)
{
    public bool NeedsMarshaling => Problems.Count > 0;
}

/// <summary>
/// Decides whether a P/Invoke declaration needs marshaling. A declaration needs none when every parameter and the
/// return type are blittable: integer and floating-point numbers, IntPtr, UIntPtr, pointers, function pointers, enums,
/// and structs with sequential or explicit layout whose fields are all blittable. A ref, out or in parameter is fine
/// when its type is blittable. These need marshaling: string, StringBuilder and other classes, arrays, delegates, bool,
/// char (unless the declaration or the struct uses CharSet.Unicode), decimal, generic types, any [MarshalAs],
/// variable arguments, and PreserveSig = false. SetLastError is reported separately.
/// </summary>
public sealed class MarshalingCheck
{
    private const string DecimalTypeName = "System.Decimal";
    private const string EnumTypeName = "System.Enum";
    private const string ReturnName = "return value";

    private readonly TypeKindResolver _types;
    private readonly Dictionary<MethodDefinitionRef, MarshalingResult> _results = new();
    private readonly Dictionary<TypeDefinitionRef, string?> _structProblems = new();

    public MarshalingCheck(TypeKindResolver types) => _types = types;

    public static bool IsPInvoke(MethodDefinitionRef method) => (method.Definition.Attributes & MethodAttributes.PinvokeImpl) != 0;

    public MarshalingResult Check(MethodDefinitionRef pinvoke)
    {
        if (!_results.TryGetValue(pinvoke, out MarshalingResult? result))
        {
            result = Compute(pinvoke);
            _results[pinvoke] = result;
        }

        return result;
    }

    private MarshalingResult Compute(MethodDefinitionRef pinvoke)
    {
        MethodDefinition definition = pinvoke.Definition;
        MetadataReader reader = pinvoke.Module.Reader;
        MethodImportAttributes import = definition.GetImport().Attributes;
        bool unicodeChars = (import & MethodImportAttributes.CharSetMask) == MethodImportAttributes.CharSetUnicode;
        var problems = new List<string>();
        MethodSignature<TypeShape> signature = definition.DecodeSignature(pinvoke.Module.Shapes, ShapeGenericContext.Positional);
        if (signature.Header.CallingConvention == SignatureCallingConvention.VarArgs)
        {
            problems.Add("variable arguments (__arglist)");
        }

        if ((definition.ImplAttributes & MethodImplAttributes.PreserveSig) == 0)
        {
            problems.Add("PreserveSig = false: a failed HRESULT becomes an exception");
        }

        Dictionary<int, Parameter> parameters = ParametersBySequence(reader, definition);
        AddProblem(problems, ReturnName, signature.ReturnType, Find(parameters, 0), unicodeChars);
        for (int i = 0; i < signature.ParameterTypes.Length; i++)
        {
            int sequence = i + 1;
            Parameter? parameter = Find(parameters, sequence);
            string name = parameter is Parameter named ? $"parameter {sequence} '{reader.GetString(named.Name)}'" : $"parameter {sequence}";
            AddProblem(problems, name, signature.ParameterTypes[i], parameter, unicodeChars);
        }

        return new MarshalingResult(problems, (import & MethodImportAttributes.SetLastError) != 0);
    }

    private void AddProblem(List<string> problems, string what, TypeShape type, Parameter? parameter, bool unicodeChars)
    {
        string typeName = TypeNameFormatter.Format(type, NameStyle.Full);
        if (parameter is Parameter withAttributes && !withAttributes.GetMarshallingDescriptor().IsNil)
        {
            problems.Add($"{what} ({typeName}): [MarshalAs]");
        }
        else if (TypeProblem(type, unicodeChars) is string problem)
        {
            problems.Add($"{what} ({typeName}): {problem}");
        }
    }

    /// <summary>Why <paramref name="type"/> needs marshaling, or null when it is blittable.</summary>
    private string? TypeProblem(TypeShape type, bool unicodeChars) => type switch
    {
        PrimitiveShape primitive => PrimitiveProblem(primitive.Code, unicodeChars),
        PointerShape or FunctionPointerShape => null,
        ByRefShape byRef => TypeProblem(byRef.Element, unicodeChars) is string inner ? "ref, out or in of a type that needs marshaling: " + inner : null,
        SZArrayShape or MultiDimArrayShape => "array",
        GenericInstanceShape => "generic type",
        GenericParameterShape => "generic parameter",
        NamedShape named => NamedProblem(_types.Resolve(named), unicodeChars),
        _ => "a type that the check does not know",
    };

    private static string? PrimitiveProblem(PrimitiveTypeCode code, bool unicodeChars) => code switch
    {
        PrimitiveTypeCode.Boolean => "bool",
        PrimitiveTypeCode.Char => unicodeChars ? null : "char without CharSet.Unicode",
        PrimitiveTypeCode.String => "string",
        PrimitiveTypeCode.Object => "object",
        PrimitiveTypeCode.TypedReference => "TypedReference",
        _ => null,
    };

    private string? NamedProblem(TypeDefinitionRef type, bool unicodeChars)
    {
        string name = TypeNameFormatter.MetadataName(type);
        if (_types.IsDelegate(type))
        {
            return "delegate " + name;
        }

        if (!_types.IsValueType(type))
        {
            return "class " + name;
        }

        if (name == DecimalTypeName)
        {
            return "decimal";
        }

        return EnumUnderlyingType(type) is TypeShape underlying ? TypeProblem(underlying, unicodeChars) : StructProblem(type);
    }

    private string? StructProblem(TypeDefinitionRef type)
    {
        if (!_structProblems.TryGetValue(type, out string? problem))
        {
            // A struct cannot contain itself by value, so this recursion ends.
            problem = ComputeStructProblem(type);
            _structProblems[type] = problem;
        }

        return problem;
    }

    private string? ComputeStructProblem(TypeDefinitionRef type)
    {
        string name = TypeNameFormatter.MetadataName(type);
        TypeAttributes attributes = type.Definition.Attributes;
        if ((attributes & TypeAttributes.LayoutMask) == TypeAttributes.AutoLayout)
        {
            return $"struct {name} has auto layout";
        }

        if (type.Definition.GetGenericParameters().Count > 0)
        {
            return $"struct {name} is generic";
        }

        bool unicodeChars = (attributes & TypeAttributes.StringFormatMask) == TypeAttributes.UnicodeClass;
        MetadataReader reader = type.Module.Reader;
        foreach (FieldDefinitionHandle handle in type.Definition.GetFields())
        {
            FieldDefinition field = reader.GetFieldDefinition(handle);
            if ((field.Attributes & FieldAttributes.Static) != 0)
            {
                continue;
            }

            string fieldName = reader.GetString(field.Name);
            if (!field.GetMarshallingDescriptor().IsNil)
            {
                return $"struct {name} field {fieldName} has [MarshalAs]";
            }

            TypeShape fieldType = field.DecodeSignature(type.Module.Shapes, ShapeGenericContext.Positional);
            if (TypeProblem(fieldType, unicodeChars) is string problem)
            {
                return $"struct {name} field {fieldName}: {problem}";
            }
        }

        return null;
    }

    private TypeShape? EnumUnderlyingType(TypeDefinitionRef type)
    {
        if (_types.BaseTypeOf(type) is not TypeDefinitionRef baseType || TypeNameFormatter.MetadataName(baseType) != EnumTypeName)
        {
            return null;
        }

        MetadataReader reader = type.Module.Reader;
        foreach (FieldDefinitionHandle handle in type.Definition.GetFields())
        {
            FieldDefinition field = reader.GetFieldDefinition(handle);
            if ((field.Attributes & FieldAttributes.Static) == 0)
            {
                return field.DecodeSignature(type.Module.Shapes, ShapeGenericContext.Positional);
            }
        }

        return null;
    }

    private static Parameter? Find(Dictionary<int, Parameter> parameters, int sequence) =>
        parameters.TryGetValue(sequence, out Parameter parameter) ? parameter : null;

    private static Dictionary<int, Parameter> ParametersBySequence(MetadataReader reader, MethodDefinition definition)
    {
        var parameters = new Dictionary<int, Parameter>();
        foreach (ParameterHandle handle in definition.GetParameters())
        {
            Parameter parameter = reader.GetParameter(handle);
            parameters[parameter.SequenceNumber] = parameter;
        }

        return parameters;
    }
}

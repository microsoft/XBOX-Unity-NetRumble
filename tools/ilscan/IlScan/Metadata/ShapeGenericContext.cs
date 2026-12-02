using System.Collections.Immutable;

namespace IlScan.Metadata;

/// <summary>
/// Generic context for signature decoding: either concrete instantiation arguments (substituted)
/// or generic parameter names (kept as parameters for display).
/// </summary>
public sealed class ShapeGenericContext
{
    public static readonly ShapeGenericContext Positional = new(
        ImmutableArray<TypeShape>.Empty,
        ImmutableArray<TypeShape>.Empty,
        ImmutableArray<string>.Empty,
        ImmutableArray<string>.Empty);

    private readonly ImmutableArray<TypeShape> _typeArguments;
    private readonly ImmutableArray<TypeShape> _methodArguments;
    private readonly ImmutableArray<string> _typeParameterNames;
    private readonly ImmutableArray<string> _methodParameterNames;

    private ShapeGenericContext(
        ImmutableArray<TypeShape> typeArguments,
        ImmutableArray<TypeShape> methodArguments,
        ImmutableArray<string> typeParameterNames,
        ImmutableArray<string> methodParameterNames)
    {
        _typeArguments = typeArguments;
        _methodArguments = methodArguments;
        _typeParameterNames = typeParameterNames;
        _methodParameterNames = methodParameterNames;
    }

    public static ShapeGenericContext WithNames(ImmutableArray<string> typeParameterNames, ImmutableArray<string> methodParameterNames) =>
        new(ImmutableArray<TypeShape>.Empty, ImmutableArray<TypeShape>.Empty, typeParameterNames, methodParameterNames);

    public static ShapeGenericContext WithArguments(ImmutableArray<TypeShape> typeArguments, ImmutableArray<TypeShape> methodArguments) =>
        new(typeArguments, methodArguments, ImmutableArray<string>.Empty, ImmutableArray<string>.Empty);

    public ShapeGenericContext WithMethodArguments(ImmutableArray<TypeShape> methodArguments) =>
        new(_typeArguments, methodArguments, _typeParameterNames, _methodParameterNames);

    public TypeShape TypeParameter(int index) =>
        index < _typeArguments.Length
            ? _typeArguments[index]
            : new GenericParameterShape(false, index, NameAt(_typeParameterNames, index));

    public TypeShape MethodParameter(int index) =>
        index < _methodArguments.Length
            ? _methodArguments[index]
            : new GenericParameterShape(true, index, NameAt(_methodParameterNames, index));

    private static string? NameAt(ImmutableArray<string> names, int index) => index < names.Length ? names[index] : null;
}

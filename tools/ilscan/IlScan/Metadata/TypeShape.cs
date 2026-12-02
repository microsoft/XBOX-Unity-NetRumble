using System.Collections.Immutable;
using System.Reflection.Metadata;

namespace IlScan.Metadata;

/// <summary>Structural, module-aware model of a type as written in a metadata signature or token.</summary>
public abstract record TypeShape;

public sealed record PrimitiveShape(PrimitiveTypeCode Code) : TypeShape;

/// <summary>A TypeDefinition or TypeReference handle that belongs to <see cref="Module"/>.</summary>
public sealed record NamedShape(AssemblyModule Module, EntityHandle Handle) : TypeShape;

public sealed record GenericInstanceShape(NamedShape Definition, ImmutableArray<TypeShape> Arguments) : TypeShape;

public sealed record SZArrayShape(TypeShape Element) : TypeShape;

public sealed record MultiDimArrayShape(TypeShape Element, int Rank) : TypeShape;

public sealed record PointerShape(TypeShape Element) : TypeShape;

public sealed record ByRefShape(TypeShape Element) : TypeShape;

public sealed record FunctionPointerShape : TypeShape;

/// <summary>An unsubstituted generic parameter (!N for a type parameter, !!N for a method parameter).</summary>
public sealed record GenericParameterShape(bool IsMethodParameter, int Index, string? Name) : TypeShape;

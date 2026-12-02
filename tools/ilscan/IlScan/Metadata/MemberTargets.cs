using System.Collections.Immutable;
using System.Reflection.Metadata;

namespace IlScan.Metadata;

/// <summary>A call/newobj/ldftn operand resolved to its declaring type, name and (substituted) signature.</summary>
public sealed record MethodTarget(
    TypeShape DeclaringType,
    string DeclaringTypeName,
    string Name,
    MethodSignature<TypeShape> Signature,
    ImmutableArray<TypeShape> MethodTypeArguments,
    MethodDefinitionRef? Definition);

/// <summary>A field operand resolved to its declaring type and name.</summary>
public sealed record FieldTarget(
    TypeShape DeclaringType,
    string Name,
    TypeShape FieldType,
    FieldDefinitionRef? Definition);

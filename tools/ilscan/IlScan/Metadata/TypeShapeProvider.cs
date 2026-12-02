using System;
using System.Collections.Immutable;
using System.Reflection.Metadata;

namespace IlScan.Metadata;

/// <summary>Decodes metadata signatures of one module into <see cref="TypeShape"/> trees.</summary>
public sealed class TypeShapeProvider : ISignatureTypeProvider<TypeShape, ShapeGenericContext>
{
    private static readonly FunctionPointerShape FunctionPointer = new();
    private readonly AssemblyModule _module;

    public TypeShapeProvider(AssemblyModule module) => _module = module;

    public TypeShape GetPrimitiveType(PrimitiveTypeCode typeCode) => new PrimitiveShape(typeCode);

    public TypeShape GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) =>
        new NamedShape(_module, handle);

    public TypeShape GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) =>
        new NamedShape(_module, handle);

    public TypeShape GetTypeFromSpecification(MetadataReader reader, ShapeGenericContext genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
        reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

    public TypeShape GetSZArrayType(TypeShape elementType) => new SZArrayShape(elementType);

    public TypeShape GetArrayType(TypeShape elementType, ArrayShape shape) => new MultiDimArrayShape(elementType, shape.Rank);

    public TypeShape GetPointerType(TypeShape elementType) => new PointerShape(elementType);

    public TypeShape GetByReferenceType(TypeShape elementType) => new ByRefShape(elementType);

    public TypeShape GetGenericInstantiation(TypeShape genericType, ImmutableArray<TypeShape> typeArguments) =>
        genericType is NamedShape named
            ? new GenericInstanceShape(named, typeArguments)
            : throw new ScanException($"Invalid generic instantiation over a non-named type in {_module.AssemblyName}.");

    public TypeShape GetGenericTypeParameter(ShapeGenericContext genericContext, int index) => genericContext.TypeParameter(index);

    public TypeShape GetGenericMethodParameter(ShapeGenericContext genericContext, int index) => genericContext.MethodParameter(index);

    public TypeShape GetFunctionPointerType(MethodSignature<TypeShape> signature) => FunctionPointer;

    public TypeShape GetModifiedType(TypeShape modifier, TypeShape unmodifiedType, bool isRequired) => unmodifiedType;

    public TypeShape GetPinnedType(TypeShape elementType) => elementType;

    /// <summary>Decodes a TypeDefinition, TypeReference or TypeSpecification token handle.</summary>
    public TypeShape FromTypeHandle(EntityHandle handle, ShapeGenericContext genericContext) => handle.Kind switch
    {
        HandleKind.TypeDefinition or HandleKind.TypeReference => new NamedShape(_module, handle),
        HandleKind.TypeSpecification => GetTypeFromSpecification(_module.Reader, genericContext, (TypeSpecificationHandle)handle, 0),
        _ => throw new ArgumentException($"Handle kind {handle.Kind} is not a type handle.", nameof(handle)),
    };
}

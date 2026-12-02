using System.Reflection.Metadata;

namespace IlScan.Metadata;

/// <summary>Where a type reference points.</summary>
internal static class TypeReferenceScope
{
    /// <summary>The resolution scope of a type reference, or of the outermost type that encloses a nested one.</summary>
    public static EntityHandle Outermost(MetadataReader reader, TypeReferenceHandle handle)
    {
        EntityHandle scope = reader.GetTypeReference(handle).ResolutionScope;
        while (scope.Kind == HandleKind.TypeReference)
        {
            scope = reader.GetTypeReference((TypeReferenceHandle)scope).ResolutionScope;
        }

        return scope;
    }
}

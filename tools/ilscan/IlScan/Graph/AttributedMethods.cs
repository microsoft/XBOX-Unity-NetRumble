using System.Collections.Generic;
using System.Reflection.Metadata;
using IlScan.Metadata;

namespace IlScan.Graph;

/// <summary>Finds the methods of the scanned assemblies that carry an attribute with a given type name, in any namespace.</summary>
public static class AttributedMethods
{
    public static IReadOnlyList<MethodDefinitionRef> Find(IReadOnlyList<AssemblyModule> modules, string attributeTypeName)
    {
        var found = new List<MethodDefinitionRef>();
        foreach (AssemblyModule module in modules)
        {
            MetadataReader reader = module.Reader;
            foreach (MethodDefinitionHandle handle in reader.MethodDefinitions)
            {
                foreach (CustomAttributeHandle attributeHandle in reader.GetMethodDefinition(handle).GetCustomAttributes())
                {
                    if (AttributeTypeIs(reader, reader.GetCustomAttribute(attributeHandle), attributeTypeName))
                    {
                        found.Add(new MethodDefinitionRef(module, handle));
                        break;
                    }
                }
            }
        }

        return found;
    }

    /// <summary>Reads the attribute's type name from the metadata tables, without loading the assembly that defines it.</summary>
    internal static bool TryGetTypeName(MetadataReader reader, CustomAttribute attribute, out StringHandle ns, out StringHandle name)
    {
        EntityHandle type = attribute.Constructor.Kind switch
        {
            HandleKind.MethodDefinition => reader.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType(),
            HandleKind.MemberReference => reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent,
            _ => default,
        };
        switch (type.Kind)
        {
            case HandleKind.TypeDefinition:
                TypeDefinition definition = reader.GetTypeDefinition((TypeDefinitionHandle)type);
                (ns, name) = (definition.Namespace, definition.Name);
                return true;
            case HandleKind.TypeReference:
                TypeReference reference = reader.GetTypeReference((TypeReferenceHandle)type);
                (ns, name) = (reference.Namespace, reference.Name);
                return true;
            default:
                (ns, name) = (default, default);
                return false;
        }
    }

    private static bool AttributeTypeIs(MetadataReader reader, CustomAttribute attribute, string typeName) =>
        TryGetTypeName(reader, attribute, out _, out StringHandle name) && reader.StringComparer.Equals(name, typeName);
}

// The names in the metadata of a .NET assembly: its types, and every identifier of the assembly, read without loading it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace ReleaseCheck;

/// <summary>Reads the names in the metadata of a .NET assembly, without loading the assembly.</summary>
internal static class AssemblyMetadata
{
    /// <summary>
    /// The names of the types that the assembly defines, nested types too, without namespaces, without generic arity and
    /// without the types that the compiler makes.
    /// </summary>
    public static IReadOnlyList<string> TypeNames(string assemblyPath)
    {
        var names = new List<string>();
        Read(assemblyPath, reader =>
        {
            foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
            {
                string name = SourceName(reader.GetString(reader.GetTypeDefinition(handle).Name));
                if (name.Length > 0)
                {
                    names.Add(name);
                }
            }
        });
        return names;
    }

    /// <summary>
    /// Adds every identifier of the assembly to <paramref name="identifiers"/>: its name, its namespaces, and the names of its
    /// types, methods, fields, properties and events. A file without .NET metadata adds nothing.
    /// </summary>
    public static void AddIdentifiers(string assemblyPath, ISet<string> identifiers)
    {
        Read(assemblyPath, reader =>
        {
            if (reader.IsAssembly)
            {
                identifiers.Add(reader.GetString(reader.GetAssemblyDefinition().Name));
            }
            foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
            {
                TypeDefinition type = reader.GetTypeDefinition(handle);
                identifiers.Add(reader.GetString(type.Namespace));
                identifiers.Add(SourceName(reader.GetString(type.Name)));
            }
            foreach (MethodDefinitionHandle handle in reader.MethodDefinitions)
            {
                identifiers.Add(reader.GetString(reader.GetMethodDefinition(handle).Name));
            }
            foreach (FieldDefinitionHandle handle in reader.FieldDefinitions)
            {
                identifiers.Add(reader.GetString(reader.GetFieldDefinition(handle).Name));
            }
            foreach (PropertyDefinitionHandle handle in reader.PropertyDefinitions)
            {
                identifiers.Add(reader.GetString(reader.GetPropertyDefinition(handle).Name));
            }
            foreach (EventDefinitionHandle handle in reader.EventDefinitions)
            {
                identifiers.Add(reader.GetString(reader.GetEventDefinition(handle).Name));
            }
        });
    }

    private static void Read(string assemblyPath, Action<MetadataReader> read)
    {
        using FileStream stream = File.OpenRead(assemblyPath);
        using var pe = new PEReader(stream);
        if (pe.HasMetadata)
        {
            read(pe.GetMetadataReader());
        }
    }

    // A type name as the source writes it: "Pool`1" becomes "Pool". Names of the compiler, such as "<>c", give "".
    private static string SourceName(string metadataName)
    {
        if (metadataName.Contains('<'))
        {
            return string.Empty;
        }
        int arity = metadataName.IndexOf('`');
        return arity < 0 ? metadataName : metadataName.Substring(0, arity);
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace IlScan.Metadata;

/// <summary>Owns one loaded assembly image and indexes its top-level types and type forwarders.</summary>
public sealed class AssemblyModule : IDisposable
{
    private readonly PEReader _peReader;
    private readonly Dictionary<(string Namespace, string Name), TypeDefinitionHandle> _topLevelTypes = new();
    private readonly Dictionary<(string Namespace, string Name), string> _forwarders = new();
    private TypeShapeProvider? _shapes;

    private AssemblyModule(string filePath, PEReader peReader)
    {
        FilePath = filePath;
        _peReader = peReader;
        Reader = peReader.GetMetadataReader();
        AssemblyName = Reader.IsAssembly
            ? Reader.GetString(Reader.GetAssemblyDefinition().Name)
            : Path.GetFileNameWithoutExtension(filePath);
        IndexTopLevelTypes();
        IndexForwarders();
    }

    public string FilePath { get; }

    public string AssemblyName { get; }

    public MetadataReader Reader { get; }

    /// <summary>Signature decoder bound to this module's handles.</summary>
    public TypeShapeProvider Shapes => _shapes ??= new TypeShapeProvider(this);

    public static AssemblyModule Open(string filePath)
    {
        PEReader peReader;
        try
        {
            // PrefetchEntireImage reads the whole file and closes the stream before the constructor returns.
            peReader = new PEReader(File.OpenRead(filePath), PEStreamOptions.PrefetchEntireImage);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ScanException($"Cannot read the assembly '{filePath}': {ex.Message}");
        }

        try
        {
            if (!peReader.HasMetadata)
            {
                throw new ScanException($"'{filePath}' has no .NET metadata.");
            }

            return new AssemblyModule(filePath, peReader);
        }
        catch (ScanException)
        {
            peReader.Dispose();
            throw;
        }
        catch (BadImageFormatException ex)
        {
            peReader.Dispose();
            throw new ScanException($"'{filePath}' is not a valid assembly: {ex.Message}");
        }
    }

    public bool TryGetTopLevelType(string ns, string name, out TypeDefinitionHandle handle) =>
        _topLevelTypes.TryGetValue((ns, name), out handle);

    public bool TryGetForwarder(string ns, string name, out string targetAssembly)
    {
        bool found = _forwarders.TryGetValue((ns, name), out string? target);
        targetAssembly = target ?? string.Empty;
        return found;
    }

    public MethodBodyBlock GetMethodBody(MethodDefinition method) =>
        _peReader.GetMethodBody(method.RelativeVirtualAddress);

    public void Dispose() => _peReader.Dispose();

    private void IndexTopLevelTypes()
    {
        foreach (TypeDefinitionHandle handle in Reader.TypeDefinitions)
        {
            TypeDefinition type = Reader.GetTypeDefinition(handle);
            if (type.GetDeclaringType().IsNil)
            {
                _topLevelTypes[(Reader.GetString(type.Namespace), Reader.GetString(type.Name))] = handle;
            }
        }
    }

    private void IndexForwarders()
    {
        foreach (ExportedTypeHandle handle in Reader.ExportedTypes)
        {
            ExportedType exported = Reader.GetExportedType(handle);
            if (!exported.IsForwarder || exported.Implementation.Kind != HandleKind.AssemblyReference)
            {
                continue;
            }

            AssemblyReference target = Reader.GetAssemblyReference((AssemblyReferenceHandle)exported.Implementation);
            _forwarders[(Reader.GetString(exported.Namespace), Reader.GetString(exported.Name))] = Reader.GetString(target.Name);
        }
    }
}

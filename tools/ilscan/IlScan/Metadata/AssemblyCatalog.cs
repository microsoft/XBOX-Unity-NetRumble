using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection.Metadata;

namespace IlScan.Metadata;

/// <summary>
/// The scanned assemblies plus every reference assembly, with type-reference resolution across assemblies,
/// including type forwarders. A catalog can also hold a class library: its assemblies load on first use and take
/// precedence over reference assemblies with the same name, so calls resolve to method bodies instead of
/// reference-assembly stubs.
/// </summary>
public sealed class AssemblyCatalog : IDisposable
{
    private const int MaxForwarderHops = 8;

    private readonly Dictionary<string, AssemblyModule> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<AssemblyModule> _modules = new();
    private readonly List<AssemblyModule> _scanned = new();
    private readonly HashSet<AssemblyModule> _classLibrary = new();
    private readonly Dictionary<string, string> _classLibraryFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(AssemblyModule Module, TypeReferenceHandle Handle), TypeDefinitionRef?> _referenceCache = new();

    private AssemblyCatalog()
    {
    }

    /// <summary>The first scanned assembly. The audit scans exactly one.</summary>
    public AssemblyModule Primary => _scanned[0];

    public IReadOnlyList<AssemblyModule> Scanned => _scanned.AsReadOnly();

    /// <summary>Every loaded assembly, in load order. Class-library assemblies join when they are first needed.</summary>
    public IReadOnlyList<AssemblyModule> Modules => _modules;

    /// <summary>One scanned assembly and its compile-time references.</summary>
    public static AssemblyCatalog Load(string primaryPath, IEnumerable<string> referencePaths)
    {
        var catalog = new AssemblyCatalog();
        try
        {
            catalog.AddScanned(AssemblyModule.Open(primaryPath));
            foreach (string path in referencePaths)
            {
                catalog.Add(AssemblyModule.Open(path));
            }
        }
        catch (ScanException)
        {
            catalog.Dispose();
            throw;
        }

        return catalog;
    }

    /// <summary>
    /// Several scanned assemblies, a class library that replaces reference assemblies of the same name, and the other
    /// compile-time references. The class-library files load on first use, in the order of <see cref="ClassLibraryFiles"/>.
    /// </summary>
    public static AssemblyCatalog LoadWithClassLibrary(IReadOnlyList<string> scannedPaths, ClassLibraryFiles classLibrary, IEnumerable<string> referencePaths)
    {
        var catalog = new AssemblyCatalog();
        try
        {
            foreach (string path in scannedPaths)
            {
                catalog.AddScanned(AssemblyModule.Open(path));
            }

            catalog.IndexClassLibrary(classLibrary);
            foreach (string path in referencePaths)
            {
                catalog.AddReferenceUnlessLoaded(AssemblyModule.Open(path));
            }
        }
        catch (ScanException)
        {
            catalog.Dispose();
            throw;
        }

        return catalog;
    }

    public bool IsScanned(AssemblyModule module) => _scanned.Contains(module);

    public bool IsClassLibrary(AssemblyModule module) => _classLibrary.Contains(module);

    public AssemblyModule? FindAssembly(string assemblyName)
    {
        if (_byName.TryGetValue(assemblyName, out AssemblyModule? module))
        {
            return module;
        }

        if (!_classLibraryFiles.Remove(assemblyName, out string? path))
        {
            return null;
        }

        AssemblyModule loaded = AssemblyModule.Open(path);
        _classLibrary.Add(loaded);
        Add(loaded);
        _byName.TryAdd(assemblyName, loaded);
        return loaded;
    }

    /// <summary>Resolves a TypeDefinition or TypeReference handle of <paramref name="module"/> to its definition.</summary>
    public TypeDefinitionRef? ResolveType(AssemblyModule module, EntityHandle handle) => handle.Kind switch
    {
        HandleKind.TypeDefinition => new TypeDefinitionRef(module, (TypeDefinitionHandle)handle),
        HandleKind.TypeReference => ResolveReference(module, (TypeReferenceHandle)handle),
        _ => null,
    };

    public void Dispose()
    {
        foreach (AssemblyModule module in _modules)
        {
            module.Dispose();
        }
    }

    private void AddScanned(AssemblyModule module)
    {
        _scanned.Add(module);
        Add(module);
    }

    private void Add(AssemblyModule module)
    {
        _modules.Add(module);
        _byName.TryAdd(module.AssemblyName, module);
    }

    /// <summary>Skips a reference that a scanned assembly, an earlier reference or the class library already provides.</summary>
    private void AddReferenceUnlessLoaded(AssemblyModule module)
    {
        if (_classLibraryFiles.ContainsKey(module.AssemblyName) || _byName.ContainsKey(module.AssemblyName))
        {
            module.Dispose();
            return;
        }

        Add(module);
    }

    private void IndexClassLibrary(ClassLibraryFiles classLibrary)
    {
        foreach (string path in classLibrary.Files)
        {
            _classLibraryFiles.TryAdd(Path.GetFileNameWithoutExtension(path), path);
        }
    }

    private TypeDefinitionRef? ResolveReference(AssemblyModule module, TypeReferenceHandle handle)
    {
        if (_referenceCache.TryGetValue((module, handle), out TypeDefinitionRef? cached))
        {
            return cached;
        }

        TypeDefinitionRef? resolved = ResolveReferenceUncached(module, handle);
        _referenceCache[(module, handle)] = resolved;
        return resolved;
    }

    private TypeDefinitionRef? ResolveReferenceUncached(AssemblyModule module, TypeReferenceHandle handle)
    {
        MetadataReader reader = module.Reader;
        TypeReference reference = reader.GetTypeReference(handle);
        string ns = reader.GetString(reference.Namespace);
        string name = reader.GetString(reference.Name);
        EntityHandle scope = reference.ResolutionScope;

        switch (scope.Kind)
        {
            case HandleKind.AssemblyReference:
                string assemblyName = reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name);
                AssemblyModule? target = FindAssembly(assemblyName);
                return target is null ? null : ResolveTopLevel(target, ns, name, 0);
            case HandleKind.TypeReference:
                TypeDefinitionRef? outer = ResolveReference(module, (TypeReferenceHandle)scope);
                return outer is null ? null : FindNested(outer.Value, name);
            default:
                return ResolveTopLevel(module, ns, name, 0);
        }
    }

    private TypeDefinitionRef? ResolveTopLevel(AssemblyModule module, string ns, string name, int hops)
    {
        if (module.TryGetTopLevelType(ns, name, out TypeDefinitionHandle handle))
        {
            return new TypeDefinitionRef(module, handle);
        }

        if (hops >= MaxForwarderHops || !module.TryGetForwarder(ns, name, out string targetAssembly))
        {
            return null;
        }

        AssemblyModule? target = FindAssembly(targetAssembly);
        return target is null ? null : ResolveTopLevel(target, ns, name, hops + 1);
    }

    internal static TypeDefinitionRef? FindNested(TypeDefinitionRef outer, string name)
    {
        MetadataReader reader = outer.Module.Reader;
        foreach (TypeDefinitionHandle nested in outer.Definition.GetNestedTypes())
        {
            if (reader.StringComparer.Equals(reader.GetTypeDefinition(nested).Name, name))
            {
                return new TypeDefinitionRef(outer.Module, nested);
            }
        }

        return null;
    }
}

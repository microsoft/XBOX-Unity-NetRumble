using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using UnityBuild.Assets;
using UnityBuild.Infrastructure;

namespace UnityBuild.Assemblies;

/// <summary>
/// A folder whose assets the catalog reads: a resolved package, a package sample, or the project's Assets folder. The
/// catalog skips the skipped folders, which are folders directly in the root.
/// </summary>
internal sealed record CatalogRoot(AssetOrigin Origin, string Directory, bool IsAssetsFolder, IReadOnlyCollection<string>? SkippedFolders = null);

/// <summary>
/// Every assembly definition, assembly definition reference, script and plug-in in the resolved packages and the
/// project's Assets folder. A script belongs to the assembly definition or reference in its folder or the nearest
/// parent folder (Unity Manual, "Assembly definitions"; UnityEditor.Scripting.ScriptCompilation.EditorBuildRules.PathFilter).
/// </summary>
internal sealed class AssemblyCatalog
{
    private const string AsmdefExtension = ".asmdef";
    private const string AsmrefExtension = ".asmref";
    private const string ScriptExtension = ".cs";
    private const string PluginExtension = ".dll";

    private readonly Dictionary<string, AssemblyDefinition> _byName;
    private readonly Dictionary<string, AssemblyDefinition> _byGuid;

    private AssemblyCatalog(
        List<AssemblyDefinition> assemblies,
        List<PrecompiledPlugin> plugins,
        List<string> problems,
        List<string> notes,
        Dictionary<string, AssemblyDefinition> byName,
        Dictionary<string, AssemblyDefinition> byGuid)
    {
        Assemblies = assemblies;
        Plugins = plugins;
        Problems = problems;
        Notes = notes;
        _byName = byName;
        _byGuid = byGuid;
    }

    public IReadOnlyList<AssemblyDefinition> Assemblies { get; }

    public IReadOnlyList<PrecompiledPlugin> Plugins { get; }

    /// <summary>Problems that Unity reports as errors. Each one fails the build.</summary>
    public IReadOnlyList<string> Problems { get; }

    public IReadOnlyList<string> Notes { get; }

    public static AssemblyCatalog Build(IReadOnlyList<CatalogRoot> roots)
    {
        var builder = new Builder();
        foreach (CatalogRoot root in roots)
        {
            builder.Add(root);
        }
        return builder.Finish();
    }

    /// <summary>Finds an assembly by "GUID:&lt;guid&gt;" or by name. Returns null when none exists.</summary>
    public AssemblyDefinition? Find(string reference)
    {
        if (reference.StartsWith(AsmdefData.GuidReferencePrefix, StringComparison.OrdinalIgnoreCase))
        {
            string guid = reference[AsmdefData.GuidReferencePrefix.Length..].ToLowerInvariant();
            return _byGuid.TryGetValue(guid, out AssemblyDefinition? byGuid) ? byGuid : null;
        }
        return _byName.TryGetValue(reference, out AssemblyDefinition? byName) ? byName : null;
    }

    private static string DirectoryKey(string directory)
    {
        return Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant();
    }

    private static bool IsManagedAssembly(string path)
    {
        try
        {
            using FileStream stream = File.OpenRead(path);
            using var reader = new PEReader(stream);
            return reader.HasMetadata;
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }

    private sealed class Scope
    {
        public Scope(string filePath, string rootDirectory, AssemblyDefinition? asmdef, string? asmrefReference)
        {
            FilePath = filePath;
            RootDirectory = rootDirectory;
            Asmdef = asmdef;
            AsmrefReference = asmrefReference;
        }

        public string FilePath { get; }

        public string RootDirectory { get; }

        public AssemblyDefinition? Asmdef { get; set; }

        public string? AsmrefReference { get; }
    }

    private sealed class Builder
    {
        private readonly List<AssemblyDefinition> _assemblies = new();
        private readonly List<PrecompiledPlugin> _plugins = new();
        private readonly List<string> _problems = new();
        private readonly List<string> _notes = new();
        private readonly Dictionary<string, Scope> _scopes = new(StringComparer.Ordinal);
        private readonly List<(string Path, string RootKey, bool InAssets)> _scripts = new();

        public void Add(CatalogRoot root)
        {
            AssetFiles files = AssetFiles.Scan(root.Directory, root.SkippedFolders);
            string rootKey = DirectoryKey(files.Root);
            foreach (string relative in files.WithExtension(AsmdefExtension))
            {
                string path = files.FullPath(relative);
                var definition = new AssemblyDefinition(AsmdefData.Read(path), path, Path.GetDirectoryName(path)!, root.Origin, MetaFile.TryRead(path)?.Guid);
                _assemblies.Add(definition);
                AddScope(new Scope(path, rootKey, definition, null));
            }
            foreach (string relative in files.WithExtension(AsmrefExtension))
            {
                string path = files.FullPath(relative);
                using JsonDocument document = JsonFiles.Read(path);
                string reference = JsonFiles.RequireString(JsonFiles.RequireObject(document.RootElement, path), "reference", path);
                AddScope(new Scope(path, rootKey, null, reference));
            }
            foreach (string relative in files.WithExtension(ScriptExtension))
            {
                _scripts.Add((files.FullPath(relative), rootKey, root.IsAssetsFolder));
            }
            foreach (string relative in files.WithExtension(PluginExtension))
            {
                AddPlugin(files.FullPath(relative), root.Origin);
            }
        }

        public AssemblyCatalog Finish()
        {
            var byName = new Dictionary<string, AssemblyDefinition>(StringComparer.Ordinal);
            var byGuid = new Dictionary<string, AssemblyDefinition>(StringComparer.Ordinal);
            foreach (AssemblyDefinition assembly in _assemblies)
            {
                if (!byName.TryAdd(assembly.Name, assembly))
                {
                    _problems.Add($"Two assembly definitions have the name '{assembly.Name}': {byName[assembly.Name].AsmdefPath} and {assembly.AsmdefPath}.");
                }
                if (assembly.Guid is null)
                {
                    _notes.Add($"{assembly.AsmdefPath} has no .meta GUID. References by GUID cannot find it.");
                }
                else
                {
                    byGuid.TryAdd(assembly.Guid, assembly);
                }
                if (assembly.Data.IncludePlatforms.Count > 0 && assembly.Data.ExcludePlatforms.Count > 0)
                {
                    assembly.AddProblem("Both 'includePlatforms' and 'excludePlatforms' are set. Unity accepts only one of them.");
                }
            }
            var catalog = new AssemblyCatalog(_assemblies, _plugins, _problems, _notes, byName, byGuid);
            ResolveAsmrefs(catalog);
            AssignScripts();
            _assemblies.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            foreach (AssemblyDefinition assembly in _assemblies)
            {
                assembly.SortSourceFiles();
            }
            return catalog;
        }

        private void AddScope(Scope scope)
        {
            string key = DirectoryKey(Path.GetDirectoryName(scope.FilePath)!);
            if (_scopes.TryGetValue(key, out Scope? existing))
            {
                _problems.Add($"The folder of {scope.FilePath} already has {existing.FilePath}. A folder can hold only one assembly definition or reference.");
                return;
            }
            _scopes[key] = scope;
        }

        private void ResolveAsmrefs(AssemblyCatalog catalog)
        {
            foreach (Scope scope in _scopes.Values)
            {
                if (scope.AsmrefReference is null)
                {
                    continue;
                }
                scope.Asmdef = catalog.Find(scope.AsmrefReference);
                if (scope.Asmdef is null)
                {
                    _problems.Add($"{scope.FilePath} references '{scope.AsmrefReference}', and no assembly definition has that name or GUID.");
                }
            }
        }

        private void AssignScripts()
        {
            foreach ((string path, string rootKey, bool inAssets) in _scripts)
            {
                Scope? scope = FindScope(path, rootKey);
                if (scope is not null)
                {
                    scope.Asmdef?.AddSourceFile(path);
                }
                else if (inAssets)
                {
                    _problems.Add($"{path} is outside every assembly definition. Unity would compile it into a predefined assembly such as Assembly-CSharp, and this tool does not build predefined assemblies.");
                }
                else
                {
                    _notes.Add($"{path} is outside every assembly definition of its package. Unity does not compile it and logs a warning. Neither does this build.");
                }
            }
        }

        private Scope? FindScope(string scriptPath, string rootKey)
        {
            string? directory = Path.GetDirectoryName(scriptPath);
            while (directory is not null)
            {
                string key = DirectoryKey(directory);
                if (_scopes.TryGetValue(key, out Scope? scope))
                {
                    return scope;
                }
                if (key == rootKey)
                {
                    return null;
                }
                directory = Path.GetDirectoryName(directory);
            }
            return null;
        }

        private void AddPlugin(string path, AssetOrigin origin)
        {
            MetaFile? meta = MetaFile.TryRead(path);
            PluginImporterSettings settings;
            if (meta is null)
            {
                if (origin.IsImmutable)
                {
                    _notes.Add($"{path} has no .meta file in an immutable package. Unity ignores it, and so does this build.");
                    return;
                }
                _notes.Add($"{path} has no .meta file. The build uses Unity's default plug-in settings: any platform, auto referenced.");
                settings = PluginImporterSettings.Default();
            }
            else if (meta.Plugin is null)
            {
                _notes.Add($"{path} has no PluginImporter settings in its .meta file. The build does not reference it.");
                return;
            }
            else
            {
                settings = meta.Plugin;
                if (!settings.Understood)
                {
                    _notes.Add($"{path}: the build cannot read the platform settings in its .meta file, so it references the plug-in on no platform.");
                }
            }
            _plugins.Add(new PrecompiledPlugin(Path.GetFileName(path), path, origin, IsManagedAssembly(path), settings));
        }
    }
}

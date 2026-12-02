// One profile of NetRumble's Editorless build, as its assemblies.json records it: each assembly's status, the compiled DLLs and the class library.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace ReleaseCheck;

/// <summary>An assembly of a profile of the Editorless build: its name, its status and the SHA-256 of its DLL.</summary>
internal sealed class EditorlessAssembly
{
    public EditorlessAssembly(string name, string status, string? dllSha256)
    {
        Name = name;
        Status = status;
        DllSha256 = dllSha256;
    }

    public string Name { get; }

    /// <summary>compiled, skipped, failed, not built or blocked.</summary>
    public string Status { get; }

    public string? DllSha256 { get; }
}

/// <summary>
/// One profile of the Editorless build of tools/unity-build, as its assemblies.json records it, with schema version 2.
/// </summary>
/// <remarks>
/// The check reads a DLL only after it compares the DLL's SHA-256 with the record, so it never judges a DLL of another build.
/// </remarks>
internal sealed class EditorlessProfile
{
    private const int SchemaVersion = 2;
    private const string AssembliesFile = "assemblies.json";

    private readonly Dictionary<string, EditorlessAssembly> _assemblies;
    private readonly string _binFolder;

    private EditorlessProfile(string name, string binFolder, Dictionary<string, EditorlessAssembly> assemblies, IReadOnlyList<string> classLibrary)
    {
        Name = name;
        _binFolder = binFolder;
        _assemblies = assemblies;
        ClassLibrary = classLibrary;
    }

    public string Name { get; }

    /// <summary>The files of the class library that the profile compiled against, and that a player of the profile holds.</summary>
    public IReadOnlyList<string> ClassLibrary { get; }

    /// <summary>The assemblies of the profile.</summary>
    public IEnumerable<EditorlessAssembly> Assemblies => _assemblies.Values;

    /// <summary>Reads the record of <paramref name="profile"/> in the output folder of the Editorless build.</summary>
    public static EditorlessProfile Read(string outputFolder, string profile)
    {
        string path = Path.Combine(outputFolder, profile, AssembliesFile);
        using JsonDocument document = Parse(path);
        JsonElement root = document.RootElement;

        if (Integer(root, "schemaVersion") != SchemaVersion || Text(root, "profile") != profile)
        {
            throw new ConfigurationException($"{profile}/{AssembliesFile} is not the record of the profile {profile} with schema version {SchemaVersion}.");
        }

        var assemblies = new Dictionary<string, EditorlessAssembly>(StringComparer.Ordinal);
        foreach (JsonElement item in Items(root, "assemblies"))
        {
            string name = Text(item, "name") ?? throw new ConfigurationException($"An assembly of {profile}/{AssembliesFile} has no name.");
            string status = Text(item, "status") ?? string.Empty;
            assemblies[name] = new EditorlessAssembly(name, status, Text(item, "dllSha256"));
        }

        var classLibrary = new List<string>();
        if (root.TryGetProperty("classLibrary", out JsonElement library) && library.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonElement file in Items(library, "files"))
            {
                string? filePath = Text(file, "path");
                if (filePath is not null && filePath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                {
                    classLibrary.Add(filePath);
                }
            }
        }

        string binFolder = Text(root, "binFolder") ?? throw new ConfigurationException($"{profile}/{AssembliesFile} names no binFolder.");
        return new EditorlessProfile(profile, binFolder, assemblies, classLibrary);
    }

    /// <summary>The record of an assembly, or null when the profile does not have it.</summary>
    public EditorlessAssembly? Find(string name) => _assemblies.TryGetValue(name, out EditorlessAssembly? assembly) ? assembly : null;

    /// <summary>
    /// The path of the DLL of a compiled assembly, after its SHA-256 matches the record. A DLL that differs from the record
    /// is a configuration error: it comes from another build.
    /// </summary>
    public string CompiledDll(EditorlessAssembly assembly)
    {
        string path = Path.Combine(_binFolder, assembly.Name + ".dll");
        string actual;
        using (FileStream stream = File.OpenRead(path))
        {
            actual = Convert.ToHexString(SHA256.HashData(stream));
        }
        if (!string.Equals(actual, assembly.DllSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationException($"The DLL of {assembly.Name} differs from the record of the profile {Name}. Build again.");
        }
        return path;
    }

    private static JsonDocument Parse(string path)
    {
        try
        {
            return JsonDocument.Parse(File.ReadAllText(path));
        }
        catch (JsonException e)
        {
            throw new ConfigurationException($"{Path.GetFileName(path)} of the Editorless build is not valid JSON: {e.Message}");
        }
    }

    private static string? Text(JsonElement element, string property)
        => element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int Integer(JsonElement element, string property)
        => element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : -1;

    private static IEnumerable<JsonElement> Items(JsonElement element, string property)
    {
        if (element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in value.EnumerateArray())
            {
                yield return item;
            }
        }
    }
}

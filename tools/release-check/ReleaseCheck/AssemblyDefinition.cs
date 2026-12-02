// The assembly definitions of a Unity project folder: each one's file, folder, name and define constraints.
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace ReleaseCheck;

/// <summary>An assembly definition of the project: its file, its folder, its name and its define constraints.</summary>
internal sealed class AssemblyDefinition
{
    public AssemblyDefinition(string path, string folder, string name, IReadOnlyList<string> defineConstraints)
    {
        Path = path;
        Folder = folder;
        Name = name;
        DefineConstraints = defineConstraints;
    }

    /// <summary>The path of the .asmdef file in the repository, with '/' between its parts.</summary>
    public string Path { get; }

    /// <summary>
    /// The folder of the .asmdef file in the repository, with '/' between its parts. Unity compiles each code file into the
    /// assembly of the nearest such folder above it.
    /// </summary>
    public string Folder { get; }

    public string Name { get; }

    public IReadOnlyList<string> DefineConstraints { get; }

    /// <summary>Reads every assembly definition under <paramref name="folder"/>, a folder of the repository.</summary>
    public static IReadOnlyList<AssemblyDefinition> ReadAll(ISourceTree tree, string folder)
    {
        var definitions = new List<AssemblyDefinition>();
        foreach (string file in tree.Files(folder, ".asmdef"))
        {
            definitions.Add(Read(tree, file));
        }
        return definitions;
    }

    /// <summary>
    /// The assembly definition of the nearest folder above <paramref name="file"/>, a path in the repository, or null. Unity
    /// compiles the file into that assembly.
    /// </summary>
    public static AssemblyDefinition? Owner(string file, IReadOnlyList<AssemblyDefinition> definitions)
    {
        AssemblyDefinition? owner = null;
        foreach (AssemblyDefinition definition in definitions)
        {
            bool inside = file.StartsWith(definition.Folder + "/", StringComparison.OrdinalIgnoreCase);
            if (inside && (owner is null || definition.Folder.Length > owner.Folder.Length))
            {
                owner = definition;
            }
        }
        return owner;
    }

    private static AssemblyDefinition Read(ISourceTree tree, string file)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(tree.ReadText(file));
            JsonElement root = document.RootElement;
            string name = root.TryGetProperty("name", out JsonElement nameValue) && nameValue.ValueKind == JsonValueKind.String
                ? nameValue.GetString() ?? string.Empty
                : string.Empty;
            if (name.Length == 0)
            {
                throw new ConfigurationException($"The assembly definition {file} of {tree.Name} has no name.");
            }

            var constraints = new List<string>();
            if (root.TryGetProperty("defineConstraints", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in list.EnumerateArray())
                {
                    constraints.Add(item.GetString() ?? string.Empty);
                }
            }
            int slash = file.LastIndexOf('/');
            return new AssemblyDefinition(file, slash < 0 ? string.Empty : file.Substring(0, slash), name, constraints);
        }
        catch (JsonException e)
        {
            throw new ConfigurationException($"The assembly definition {file} of {tree.Name} is not valid JSON: {e.Message}");
        }
    }

    /// <summary>True when one of the define constraints is <paramref name="constraint"/>, with any spaces between its parts.</summary>
    public bool HasConstraint(string constraint)
    {
        string wanted = WithoutSpaces(constraint);
        foreach (string defined in DefineConstraints)
        {
            if (string.Equals(WithoutSpaces(defined), wanted, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>True when a define constraint names <paramref name="define"/>.</summary>
    public bool MentionsDefine(string define)
    {
        foreach (string defined in DefineConstraints)
        {
            foreach (string part in defined.Split(new[] { '|', '&', '!', '(', ')', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (string.Equals(part, define, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static string WithoutSpaces(string text) => text.Replace(" ", string.Empty).Replace("\t", string.Empty);
}

// The development code of NetRumble and the PlayFab adapter, found in the source: the types that only the Editor and development builds may hold.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ReleaseCheck;

/// <summary>A type of the development code, with the file that declares it and why it counts as development code.</summary>
internal sealed class DevelopmentType
{
    public DevelopmentType(string name, string file, string reason)
    {
        Name = name;
        File = file;
        Reason = reason;
    }

    /// <summary>The name of the type, without its namespace and without generic parameters.</summary>
    public string Name { get; }

    /// <summary>The file that declares the type, as a path in the repository.</summary>
    public string File { get; }

    /// <summary>Why the type counts as development code.</summary>
    public string Reason { get; }
}

/// <summary>
/// The development code of NetRumble and the PlayFab adapter, found in the source, so nobody keeps a list of names by hand.
/// </summary>
/// <remarks>
/// <para>
/// A type is development code when its file belongs to a development assembly; when the first line of its file is a comment
/// that says the marker words, "DEVELOPMENT ONLY"; or when its file is a development file of the PlayFab adapter: a file whose first
/// line is the "#if" of the development define constraint, or whose name starts with "Development".
/// </para>
/// <para>
/// The types come from a plain reading of the declarations: a line that starts with attributes and modifiers, then class,
/// struct, interface, enum or record, and the name. Delegates and the members that a development "#if" hides in a release
/// file are not on the list. A member like that usually uses a development type, so the release player does not compile
/// without its "#if".
/// </para>
/// </remarks>
internal sealed class DevelopmentCode
{
    // A type declaration at the start of a line: attributes and modifiers, then the kind of type and its name.
    private static readonly Regex TypeDeclaration = new(
        @"^[ \t]*(?:\[[^\]\r\n]*\][ \t]*)*(?:(?:public|internal|private|protected|static|sealed|abstract|partial|readonly|ref|unsafe|new|file)[ \t]+)*(?:class|struct|interface|enum|record(?:[ \t]+(?:class|struct))?)[ \t]+(?<name>[A-Za-z_][A-Za-z0-9_]*)",
        RegexOptions.Multiline | RegexOptions.CultureInvariant);

    private readonly HashSet<string> _developmentFiles;

    private DevelopmentCode(IReadOnlyList<DevelopmentType> assemblyTypes, IReadOnlyList<DevelopmentType> markedTypes, int files, HashSet<string> developmentFiles)
    {
        AssemblyTypes = assemblyTypes;
        MarkedTypes = markedTypes;
        Files = files;
        _developmentFiles = developmentFiles;
    }

    /// <summary>The types of the development assemblies.</summary>
    public IReadOnlyList<DevelopmentType> AssemblyTypes { get; }

    /// <summary>The types of the marked files and of the PlayFab adapter's development files, which can sit in a release assembly.</summary>
    public IReadOnlyList<DevelopmentType> MarkedTypes { get; }

    /// <summary>The number of files that declare development types.</summary>
    public int Files { get; }

    /// <summary>
    /// Finds the development code in one version of the repository, with the rules and the assembly definitions of that
    /// version.
    /// </summary>
    public static DevelopmentCode Find(ISourceTree tree, ReleaseRules rules, IReadOnlyList<AssemblyDefinition> definitions)
    {
        DevelopmentCodeRules code = rules.DevelopmentCode;
        var developmentNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (DevelopmentAssembly assembly in rules.DevelopmentAssemblies)
        {
            developmentNames.Add(assembly.Name);
        }

        var assemblyTypes = new List<DevelopmentType>();
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var developmentFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in tree.Files(code.AssetsFolder, ".cs"))
        {
            AssemblyDefinition? owner = AssemblyDefinition.Owner(file, definitions);
            if (owner is not null && developmentNames.Contains(owner.Name))
            {
                developmentFiles.Add(file);
                AddTypes(tree, file, $"in the development assembly {owner.Name}", assemblyTypes, files);
            }
        }

        var markedTypes = new List<DevelopmentType>();
        var markedFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string folder in code.MarkerFolders)
        {
            foreach (string file in tree.Files(folder, ".cs"))
            {
                string first = FirstLine(tree.ReadText(file));
                if (first.StartsWith("//", StringComparison.Ordinal) && first.Contains(code.MarkerText, StringComparison.Ordinal))
                {
                    markedFiles.TryAdd(file, $"in a file whose first line says \"{code.MarkerText}\"");
                }
            }
        }
        Regex developmentIf = IfOf(code.DefineConstraint);
        foreach (string file in tree.Files(code.PlayFabAdapterFolder, ".cs"))
        {
            bool developmentFile = developmentIf.IsMatch(FirstLine(tree.ReadText(file)))
                || FileName(file).StartsWith(code.PlayFabAdapterFilePrefix, StringComparison.Ordinal);
            if (developmentFile)
            {
                markedFiles.TryAdd(file, "in a development file of the PlayFab adapter");
            }
        }
        foreach (KeyValuePair<string, string> marked in markedFiles)
        {
            developmentFiles.Add(marked.Key);
            AddTypes(tree, marked.Key, marked.Value, markedTypes, files);
        }
        return new DevelopmentCode(assemblyTypes, markedTypes, files.Count, developmentFiles);
    }

    /// <summary>True when <paramref name="path"/>, a path in the repository, is a file of the development code.</summary>
    public bool IsDevelopmentFile(string path) => _developmentFiles.Contains(path);

    /// <summary>The names of the types that <paramref name="text"/>, the text of a code file, declares, by the plain reading.</summary>
    public static IEnumerable<string> DeclaredTypeNames(string text)
    {
        foreach (Match match in TypeDeclaration.Matches(text))
        {
            yield return match.Groups["name"].Value;
        }
    }

    /// <summary>
    /// The "#if" line of the define constraint: "#if", then the parts of the constraint with "||" between them, such as
    /// "#if UNITY_EDITOR || DEVELOPMENT_BUILD".
    /// </summary>
    private static Regex IfOf(string constraint)
    {
        var parts = new List<string>();
        foreach (string part in constraint.Split("||", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            parts.Add(Regex.Escape(part));
        }
        return new Regex($"^#if[ \\t]+{string.Join("[ \\t]*\\|\\|[ \\t]*", parts)}[ \\t]*$", RegexOptions.CultureInvariant);
    }

    private static string FileName(string path) => path.Substring(path.LastIndexOf('/') + 1);

    private static string FirstLine(string text)
    {
        int end = text.IndexOf('\n');
        return (end < 0 ? text : text.Substring(0, end)).Trim();
    }

    private static void AddTypes(ISourceTree tree, string file, string reason, List<DevelopmentType> types, HashSet<string> files)
    {
        foreach (string name in DeclaredTypeNames(tree.ReadText(file)))
        {
            types.Add(new DevelopmentType(name, file, reason));
            files.Add(file);
        }
    }
}

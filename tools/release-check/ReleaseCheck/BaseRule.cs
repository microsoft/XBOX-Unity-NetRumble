// The rule of the base, part of check (c): code that was development code at a base commit must not move into release code.
using System;
using System.Collections.Generic;
using System.IO;

namespace ReleaseCheck;

/// <summary>A release assembly of the release profile and the names of the types that its DLL holds.</summary>
internal sealed class ReleaseAssemblyTypes
{
    public ReleaseAssemblyTypes(string assembly, IReadOnlyList<string> typeNames)
    {
        Assembly = assembly;
        TypeNames = typeNames;
    }

    public string Assembly { get; }

    public IReadOnlyList<string> TypeNames { get; }
}

/// <summary>A type that the head declares outside its development code: the file and the assembly of the file.</summary>
internal sealed class ReleaseDeclaration
{
    public ReleaseDeclaration(string file, string assembly)
    {
        File = file;
        Assembly = assembly;
    }

    /// <summary>The file, as a path in the repository.</summary>
    public string File { get; }

    /// <summary>The assembly that Unity compiles the file into, or "" when no assembly definition of the read folders owns it.</summary>
    public string Assembly { get; }
}

/// <summary>
/// The rule of the base. Check (c) finds the development code where the head declares it, so a development type that moves
/// into a file without the marker leaves its list, and check (c) does not see it. The base still has the type on its list.
/// So the rule fails when a type that was development code at the base is held by a release assembly of the head, and the
/// head declares it in a file outside its development code. A type that leaves the development code on purpose needs a
/// promotion, with its reason, in release-rules.json.
/// </summary>
/// <remarks>
/// It compares names, so it does not see a move with a rename. It knows only the development code that the base marked,
/// and it does not see the members that a development "#if" hides in a release file.
/// </remarks>
internal sealed class BaseRule
{
    private readonly Dictionary<string, DevelopmentType> _baseTypes = new(StringComparer.Ordinal);

    private BaseRule(string commit, DevelopmentCode baseCode)
    {
        Commit = commit;
        foreach (DevelopmentType type in baseCode.AssemblyTypes)
        {
            _baseTypes.TryAdd(type.Name, type);
        }
        foreach (DevelopmentType type in baseCode.MarkedTypes)
        {
            _baseTypes.TryAdd(type.Name, type);
        }
    }

    /// <summary>The full hash of the base.</summary>
    public string Commit { get; }

    /// <summary>The short hash of the base, for messages.</summary>
    public string ShortCommit => Commit.Substring(0, 7);

    /// <summary>The number of names of the development code at the base.</summary>
    public int Count => _baseTypes.Count;

    /// <summary>
    /// Reads the development code of <paramref name="revision"/> with Git, with the rules file of that commit at the path of
    /// <paramref name="rulesFile"/> in the repository, so a list of development assemblies that the head changed does not
    /// change what the base had.
    /// </summary>
    public static BaseRule Read(string repository, string revision, string rulesFile)
    {
        string commit = CommitTree.Resolve(repository, revision);
        string rulesPath = Path.GetRelativePath(repository, Path.GetFullPath(rulesFile)).Replace('\\', '/');
        if (rulesPath == ".." || rulesPath.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(rulesPath))
        {
            throw new ConfigurationException("The rule of the base reads the rules file of the base, so the rules file must be in the repository.");
        }

        string rulesText;
        try
        {
            rulesText = CommitTree.ReadFile(repository, commit, rulesPath);
        }
        catch (ConfigurationException)
        {
            throw new ConfigurationException($"The base {commit.Substring(0, 7)} has no {rulesPath}, so it has no list of development code.");
        }
        ReleaseRules rules = ReleaseRules.Parse(rulesText, $"{rulesPath} of the base {commit.Substring(0, 7)}");

        var folders = new SortedSet<string>(StringComparer.Ordinal) { rules.DevelopmentCode.AssetsFolder, rules.DevelopmentCode.PlayFabAdapterFolder };
        folders.UnionWith(rules.DevelopmentCode.MarkerFolders);
        CommitTree tree = CommitTree.Read(repository, commit, folders);
        IReadOnlyList<AssemblyDefinition> definitions = AssemblyDefinition.ReadAll(tree, rules.DevelopmentCode.AssetsFolder);
        return new BaseRule(commit, DevelopmentCode.Find(tree, rules, definitions));
    }

    /// <summary>
    /// Adds one problem for each type that a release assembly of the head holds, that was development code at the base, and
    /// that the head declares outside its development code. A type that is still development code at the head is the
    /// business of the check of names, and a promoted type passes with a note.
    /// </summary>
    public void Check(
        IReadOnlyList<ReleaseAssemblyTypes> releaseAssemblies,
        DevelopmentCode head,
        IReadOnlyDictionary<string, List<ReleaseDeclaration>> declarations,
        IReadOnlyList<Promotion> promotions,
        List<string> problems,
        List<string> notes)
    {
        var headNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (DevelopmentType type in head.AssemblyTypes)
        {
            headNames.Add(type.Name);
        }
        foreach (DevelopmentType type in head.MarkedTypes)
        {
            headNames.Add(type.Name);
        }
        var promoted = new Dictionary<string, Promotion>(StringComparer.Ordinal);
        foreach (Promotion promotion in promotions)
        {
            promoted[promotion.Type] = promotion;
        }

        foreach (ReleaseAssemblyTypes assembly in releaseAssemblies)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string name in assembly.TypeNames)
            {
                if (!seen.Add(name) || headNames.Contains(name) || !_baseTypes.TryGetValue(name, out DevelopmentType? was))
                {
                    continue;
                }
                if (promoted.TryGetValue(name, out Promotion? promotion))
                {
                    notes.Add($"The type {name} left the development code by a promotion of release-rules.json: {promotion.Reason}");
                    continue;
                }
                problems.Add($"(c) The type {name} was development code at the base {ShortCommit}: {was.Reason} ({was.File}). At the head, the release assembly {assembly.Assembly} holds it, declared in {Where(name, assembly.Assembly, declarations)}, outside the development code. Move it back, or promote it with its reason in developmentCode.promotions of release-rules.json.");
            }
        }
    }

    // The files that declare the type in the assembly; else every file outside the development code that declares it.
    private static string Where(string name, string assembly, IReadOnlyDictionary<string, List<ReleaseDeclaration>> declarations)
    {
        if (!declarations.TryGetValue(name, out List<ReleaseDeclaration>? found) || found.Count == 0)
        {
            return "a file outside the folders that the check reads";
        }
        var files = new List<string>();
        foreach (ReleaseDeclaration declaration in found)
        {
            if (declaration.Assembly == assembly)
            {
                files.Add(declaration.File);
            }
        }
        if (files.Count == 0)
        {
            foreach (ReleaseDeclaration declaration in found)
            {
                files.Add(declaration.File);
            }
        }
        return string.Join(", ", files);
    }
}

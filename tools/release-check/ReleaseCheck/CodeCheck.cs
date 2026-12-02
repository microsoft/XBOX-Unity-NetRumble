// The release check of the code: the development assemblies keep their define constraint, the release profile skips them, and no release assembly holds a development type.
using System;
using System.Collections.Generic;
using System.IO;

namespace ReleaseCheck;

/// <summary>
/// The release check of the code, checks (a) to (c) of NetRumble's release record. It reads the source, the assembly
/// definitions and the release profile of the Editorless build, so it needs no Unity run.
/// </summary>
/// <remarks>
/// <para>
/// (a) Constraints: each development assembly has its assembly definition, with its name and with the define constraint of
/// development code. Each assembly definition whose define constraints name DEVELOPMENT_BUILD is on the list, so the list
/// stays complete.
/// </para>
/// <para>
/// (b) Profile: the release profile of the Editorless build skips each development assembly.
/// </para>
/// <para>
/// (c) Names: no assembly of NetRumble or the PlayFab adapter that the release profile compiles holds a type of the development code.
/// A release type must not share its name with a development type, because the check compares the names without their
/// namespaces, so it also finds a development type that moved to another namespace.
/// </para>
/// <para>
/// With a base commit, (c) also applies the rule of the base (<see cref="BaseRule"/>): a type that was development code at the
/// base must not reach a release assembly from a file outside the development code. Without a base, that rule does not run,
/// and the report says so.
/// </para>
/// </remarks>
internal sealed class CodeCheck : ICheck
{
    private const string RepoOption = "--repo";
    private const string EditorlessOption = "--editorless";
    private const string BaseOption = "--base";
    private const string DevelopmentDefine = "DEVELOPMENT_BUILD";

    public string Command => "code";

    public string Usage => $"{RepoOption} <repository> {EditorlessOption} <NetRumble's Editorless build folder> [{BaseOption} <commit>]: checks (a) to (c), and with a base, the rule of the base.";

    public CheckReport Run(CommandLine commandLine, ReleaseRules rules)
    {
        string repository = Inputs.Repository(commandLine.Required(RepoOption));
        var head = new WorkingTree(repository);
        IReadOnlyList<AssemblyDefinition> definitions = AssemblyDefinition.ReadAll(head, rules.DevelopmentCode.AssetsFolder);
        EditorlessProfile release = EditorlessProfile.Read(Path.GetFullPath(commandLine.Required(EditorlessOption)), rules.DevelopmentCode.ReleaseProfile);
        DevelopmentCode code = DevelopmentCode.Find(head, rules, definitions);
        string? baseRevision = commandLine.Optional(BaseOption);
        BaseRule? baseRule = baseRevision is null ? null : BaseRule.Read(repository, baseRevision, commandLine.Required(CommandLine.RulesOption));

        var problems = new List<string>();
        CheckConstraints(rules, definitions, problems);
        CheckProfile(rules, release, problems);
        IReadOnlyList<ReleaseAssemblyTypes> releaseAssemblies = ReleaseAssemblies(rules, release);
        CheckNames(releaseAssemblies, code, problems);

        var notes = new List<string>
        {
            $"The development code has {code.AssemblyTypes.Count + code.MarkedTypes.Count} types in {code.Files} files.",
        };
        string baseScope;
        if (baseRule is null)
        {
            notes.Add($"The rule of the base did not run, because the command line names no base ({BaseOption}).");
            baseScope = "No base.";
        }
        else
        {
            baseRule.Check(releaseAssemblies, code, ReleaseDeclarations(head, rules, code), rules.DevelopmentCode.Promotions, problems, notes);
            notes.Add($"The rule of the base compared the {baseRule.Count} names of the development code at the base {baseRule.ShortCommit}.");
            baseScope = $"Base {baseRule.ShortCommit}.";
        }
        string scope = $"{rules.DevelopmentAssemblies.Count} development assemblies, {definitions.Count} assembly definitions, {releaseAssemblies.Count} release assemblies of the profile {release.Name}. {baseScope}";
        return new CheckReport("Release check of the code, (a) to (c)", scope, problems, notes);
    }

    private static void CheckConstraints(ReleaseRules rules, IReadOnlyList<AssemblyDefinition> definitions, List<string> problems)
    {
        string constraint = rules.DevelopmentCode.DefineConstraint;
        var listed = new HashSet<string>(StringComparer.Ordinal);
        foreach (DevelopmentAssembly assembly in rules.DevelopmentAssemblies)
        {
            listed.Add(assembly.Name);
            AssemblyDefinition? definition = Find(definitions, assembly.Asmdef);
            if (definition is null)
            {
                problems.Add($"(a) The assembly definition {assembly.Asmdef} of {assembly.Name} is missing. Update developmentAssemblies.");
            }
            else if (definition.Name != assembly.Name)
            {
                problems.Add($"(a) {assembly.Asmdef} names the assembly {definition.Name}, not {assembly.Name}. Update developmentAssemblies.");
            }
            else if (!definition.HasConstraint(constraint))
            {
                problems.Add($"(a) {assembly.Name} lost its define constraint \"{constraint}\", so a release player would compile it ({assembly.Asmdef}).");
            }
        }

        foreach (AssemblyDefinition definition in definitions)
        {
            if (definition.MentionsDefine(DevelopmentDefine) && !listed.Contains(definition.Name))
            {
                problems.Add($"(a) {definition.Name} has a define constraint with {DevelopmentDefine}, but developmentAssemblies does not name it. Add it ({definition.Path}).");
            }
        }
    }

    private static void CheckProfile(ReleaseRules rules, EditorlessProfile release, List<string> problems)
    {
        foreach (DevelopmentAssembly assembly in rules.DevelopmentAssemblies)
        {
            EditorlessAssembly? record = release.Find(assembly.Name);
            if (record is null)
            {
                problems.Add($"(b) The profile {release.Name} of the Editorless build has no record of {assembly.Name}.");
            }
            else if (record.Status != "skipped")
            {
                problems.Add($"(b) The profile {release.Name} of the Editorless build did not skip {assembly.Name}: its status is {record.Status}.");
            }
        }
    }

    // The type names of each assembly of NetRumble and the PlayFab adapter that the release profile compiled, from its DLL.
    private static IReadOnlyList<ReleaseAssemblyTypes> ReleaseAssemblies(ReleaseRules rules, EditorlessProfile release)
    {
        var assemblies = new List<ReleaseAssemblyTypes>();
        foreach (EditorlessAssembly assembly in release.Assemblies)
        {
            if (assembly.Status == "compiled" && HasPrefix(assembly.Name, rules.DevelopmentCode.ScannedAssemblyPrefixes))
            {
                assemblies.Add(new ReleaseAssemblyTypes(assembly.Name, AssemblyMetadata.TypeNames(release.CompiledDll(assembly))));
            }
        }
        return assemblies;
    }

    private static void CheckNames(IReadOnlyList<ReleaseAssemblyTypes> releaseAssemblies, DevelopmentCode code, List<string> problems)
    {
        var development = new Dictionary<string, DevelopmentType>(StringComparer.Ordinal);
        foreach (DevelopmentType type in code.AssemblyTypes)
        {
            development.TryAdd(type.Name, type);
        }
        foreach (DevelopmentType type in code.MarkedTypes)
        {
            development.TryAdd(type.Name, type);
        }

        foreach (ReleaseAssemblyTypes assembly in releaseAssemblies)
        {
            foreach (string name in assembly.TypeNames)
            {
                if (development.TryGetValue(name, out DevelopmentType? type))
                {
                    problems.Add($"(c) The release assembly {assembly.Assembly} holds the type {name}, which is development code: {type.Reason} ({type.File}).");
                }
            }
        }
    }

    // The types that the head declares in files outside its development code, under NetRumble's assets and the PlayFab
    // adapter, each with the assembly of its file. The rule of the base names these files.
    private static IReadOnlyDictionary<string, List<ReleaseDeclaration>> ReleaseDeclarations(ISourceTree head, ReleaseRules rules, DevelopmentCode code)
    {
        string[] folders = { rules.DevelopmentCode.AssetsFolder, rules.DevelopmentCode.PlayFabAdapterFolder };
        var definitions = new List<AssemblyDefinition>();
        var definitionPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string folder in folders)
        {
            foreach (AssemblyDefinition definition in AssemblyDefinition.ReadAll(head, folder))
            {
                if (definitionPaths.Add(definition.Path))
                {
                    definitions.Add(definition);
                }
            }
        }

        // One folder can hold the other, so each file counts once.
        var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var declarations = new Dictionary<string, List<ReleaseDeclaration>>(StringComparer.Ordinal);
        foreach (string folder in folders)
        {
            foreach (string file in head.Files(folder, ".cs"))
            {
                if (!seenFiles.Add(file))
                {
                    continue;
                }
                if (code.IsDevelopmentFile(file))
                {
                    continue;
                }
                string assembly = AssemblyDefinition.Owner(file, definitions)?.Name ?? string.Empty;
                foreach (string name in DevelopmentCode.DeclaredTypeNames(head.ReadText(file)))
                {
                    if (!declarations.TryGetValue(name, out List<ReleaseDeclaration>? list))
                    {
                        list = new List<ReleaseDeclaration>();
                        declarations[name] = list;
                    }
                    list.Add(new ReleaseDeclaration(file, assembly));
                }
            }
        }
        return declarations;
    }

    private static AssemblyDefinition? Find(IReadOnlyList<AssemblyDefinition> definitions, string path)
    {
        foreach (AssemblyDefinition definition in definitions)
        {
            if (string.Equals(definition.Path, path, StringComparison.OrdinalIgnoreCase))
            {
                return definition;
            }
        }
        return null;
    }

    private static bool HasPrefix(string name, IReadOnlyList<string> prefixes)
    {
        foreach (string prefix in prefixes)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }
}

/// <summary>The inputs that several checks share.</summary>
internal static class Inputs
{
    /// <summary>The full path of the repository, which must exist.</summary>
    public static string Repository(string path)
    {
        string full = Path.GetFullPath(path);
        return Directory.Exists(full) ? full : throw new ConfigurationException("The repository folder does not exist.");
    }
}

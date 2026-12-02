// The rules file of the release checks, read and checked once: the development assemblies, the development code and the rules for the files of a package.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace ReleaseCheck;

/// <summary>
/// The rules of the release checks, from release-rules.json: the development assemblies, which a release build leaves out,
/// where the checks find the other development code, and the allow lists and the deny rules for the files of a package.
/// </summary>
/// <remarks>
/// The loader checks every rule, so a check gets only valid rules. Each development assembly also gives a deny rule for its
/// DLL, so the file check and the list of development assemblies never disagree. The allow list of a console package is
/// optional, because the rules file of an earlier commit, which the rule of the base reads, has none. The deny rules are
/// the same for a PC package and a console package.
/// </remarks>
internal sealed class ReleaseRules
{
    private static readonly Regex AssemblyName = new("^[A-Za-z_][A-Za-z0-9_]*(?:\\.[A-Za-z_][A-Za-z0-9_]*)*$", RegexOptions.CultureInvariant);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private ReleaseRules(
        IReadOnlyList<DevelopmentAssembly> developmentAssemblies,
        DevelopmentCodeRules developmentCode,
        IReadOnlyList<PathRule> allowedFiles,
        IReadOnlyList<PathRule>? consoleAllowedFiles,
        IReadOnlyList<PathRule> deniedFiles)
    {
        DevelopmentAssemblies = developmentAssemblies;
        DevelopmentCode = developmentCode;
        AllowedFiles = allowedFiles;
        ConsoleAllowedFiles = consoleAllowedFiles;
        DeniedFiles = deniedFiles;
    }

    /// <summary>The assemblies that only the Editor and development builds compile, with their assembly definitions.</summary>
    public IReadOnlyList<DevelopmentAssembly> DevelopmentAssemblies { get; }

    /// <summary>Where the checks find the development code, and how the release build is named.</summary>
    public DevelopmentCodeRules DevelopmentCode { get; }

    /// <summary>The allow list of a PC package: each file of the package must match one of these rules.</summary>
    public IReadOnlyList<PathRule> AllowedFiles { get; }

    /// <summary>The allow list of a console package, or null when the rules file has none.</summary>
    public IReadOnlyList<PathRule>? ConsoleAllowedFiles { get; }

    /// <summary>The deny rules: a file of a package that matches one fails the check, also when the allow list has it.</summary>
    public IReadOnlyList<PathRule> DeniedFiles { get; }

    /// <summary>Reads and checks the rules file at <paramref name="path"/>.</summary>
    public static ReleaseRules Load(string path) => Parse(File.ReadAllText(path), Path.GetFileName(path));

    /// <summary>Reads and checks the text of a rules file, such as the rules file of a base commit, named <paramref name="name"/> in messages.</summary>
    public static ReleaseRules Parse(string text, string name)
    {
        RulesFile file;
        try
        {
            file = JsonSerializer.Deserialize<RulesFile>(text, JsonOptions)
                ?? throw new ConfigurationException($"The rules file {name} is empty.");
        }
        catch (JsonException e)
        {
            throw new ConfigurationException($"The rules file {name} is not valid: {e.Message}");
        }

        DevelopmentAssembly[] assemblies = ReadAssemblies(file.DevelopmentAssemblies);
        DevelopmentCodeRules code = DevelopmentCodeRules.From(file.DevelopmentCode);
        PathRule[] allowed = ReadRules(file.PackageFiles?.Allow, "packageFiles.allow");
        PathRule[]? consoleAllowed = file.ConsolePackageFiles is null ? null : ReadRules(file.ConsolePackageFiles.Allow, "consolePackageFiles.allow");
        var denied = new List<PathRule>(ReadRules(file.PackageFiles?.Deny, "packageFiles.deny"));
        foreach (DevelopmentAssembly assembly in assemblies)
        {
            denied.Add(new PathRule(new PathPattern($"**/{assembly.Name}.dll"), $"The DLL of the development assembly {assembly.Name}, which only the Editor and development builds compile."));
        }
        return new ReleaseRules(assemblies, code, allowed, consoleAllowed, denied.ToArray());
    }

    /// <summary>
    /// Checks that <paramref name="path"/> is a path in the repository: relative, with '/' between its parts, and with no
    /// part that leaves a folder.
    /// </summary>
    internal static string RepositoryPath(string? path, string field)
    {
        string value = path ?? string.Empty;
        bool plain = value.Length > 0 && !value.Contains('\\') && !value.StartsWith('/') && !value.Contains(':');
        foreach (string part in value.Split('/'))
        {
            plain &= part.Length > 0 && part != "." && part != "..";
        }
        return plain ? value : throw new ConfigurationException($"{field} must be a path in the repository, with '/' between its parts: '{value}'.");
    }

    private static DevelopmentAssembly[] ReadAssemblies(List<AssemblyEntry>? entries)
    {
        if (entries is null || entries.Count == 0)
        {
            throw new ConfigurationException("The rules file names no development assembly.");
        }
        var assemblies = new List<DevelopmentAssembly>();
        foreach (AssemblyEntry entry in entries)
        {
            string assembly = entry.Name ?? string.Empty;
            if (!AssemblyName.IsMatch(assembly))
            {
                throw new ConfigurationException($"'{assembly}' in developmentAssemblies is not an assembly name.");
            }
            if (assemblies.Exists(known => known.Name == assembly))
            {
                throw new ConfigurationException($"developmentAssemblies names {assembly} twice.");
            }
            assemblies.Add(new DevelopmentAssembly(assembly, RepositoryPath(entry.Asmdef, $"The asmdef of {assembly}")));
        }
        return assemblies.ToArray();
    }

    private static PathRule[] ReadRules(List<RuleEntry>? entries, string section)
    {
        if (entries is null || entries.Count == 0)
        {
            throw new ConfigurationException($"The rules file has no rule in {section}.");
        }
        var rules = new List<PathRule>();
        foreach (RuleEntry entry in entries)
        {
            string why = entry.Why?.Trim() ?? string.Empty;
            if (why.Length == 0)
            {
                throw new ConfigurationException($"The rule '{entry.Pattern}' in {section} gives no reason in 'why'.");
            }
            rules.Add(new PathRule(new PathPattern(entry.Pattern ?? string.Empty), why));
        }
        return rules.ToArray();
    }
}

/// <summary>A development assembly: its name and the path of its assembly definition in the repository.</summary>
internal sealed class DevelopmentAssembly
{
    public DevelopmentAssembly(string name, string asmdef)
    {
        Name = name;
        Asmdef = asmdef;
    }

    public string Name { get; }

    public string Asmdef { get; }
}

/// <summary>Where the release check of the code finds the development code, and which build is the release build.</summary>
internal sealed class DevelopmentCodeRules
{
    private DevelopmentCodeRules(DevelopmentCodeEntry entry)
    {
        DefineConstraint = Required(entry.DefineConstraint, "developmentCode.defineConstraint");
        AssetsFolder = ReleaseRules.RepositoryPath(entry.AssetsFolder, "developmentCode.assetsFolder");
        MarkerText = Required(entry.MarkerText, "developmentCode.markerText");
        MarkerFolders = Paths(entry.MarkerFolders, "developmentCode.markerFolders");
        PlayFabAdapterFolder = ReleaseRules.RepositoryPath(entry.PlayFabAdapterFolder, "developmentCode.playFabAdapterFolder");
        PlayFabAdapterFilePrefix = Required(entry.PlayFabAdapterFilePrefix, "developmentCode.playFabAdapterFilePrefix");
        ReleaseProfile = Required(entry.ReleaseProfile, "developmentCode.releaseProfile");
        ScannedAssemblyPrefixes = Values(entry.ScannedAssemblyPrefixes, "developmentCode.scannedAssemblyPrefixes");
        Promotions = ReadPromotions(entry.Promotions);
    }

    /// <summary>The define constraint of a development assembly, such as "UNITY_EDITOR || DEVELOPMENT_BUILD".</summary>
    public string DefineConstraint { get; }

    /// <summary>The Assets folder of NetRumble, which holds its assembly definitions.</summary>
    public string AssetsFolder { get; }

    /// <summary>The words that the first line of a development-only file says, in a comment.</summary>
    public string MarkerText { get; }

    /// <summary>The folders whose code files can carry the marker.</summary>
    public IReadOnlyList<string> MarkerFolders { get; }

    /// <summary>The folder of NetRumble's PlayFab adapter.</summary>
    public string PlayFabAdapterFolder { get; }

    /// <summary>The start of the name of each development file of the PlayFab adapter.</summary>
    public string PlayFabAdapterFilePrefix { get; }

    /// <summary>The profile of the Editorless build that is the release player.</summary>
    public string ReleaseProfile { get; }

    /// <summary>The starts of the names of the assemblies whose types the check of names scans: NetRumble's.</summary>
    public IReadOnlyList<string> ScannedAssemblyPrefixes { get; }

    /// <summary>
    /// The types that leave the development code on purpose, each with its reason. The rule of the base lets them move into
    /// release code. The list is empty when nobody promotes a type.
    /// </summary>
    public IReadOnlyList<Promotion> Promotions { get; }

    public static DevelopmentCodeRules From(DevelopmentCodeEntry? entry)
        => new(entry ?? throw new ConfigurationException("The rules file has no developmentCode section."));

    private static Promotion[] ReadPromotions(List<PromotionEntry>? entries)
    {
        var promotions = new List<Promotion>();
        foreach (PromotionEntry entry in entries ?? new List<PromotionEntry>())
        {
            string type = entry.Type?.Trim() ?? string.Empty;
            string reason = entry.Reason?.Trim() ?? string.Empty;
            if (type.Length == 0 || reason.Length == 0)
            {
                throw new ConfigurationException("Each entry of developmentCode.promotions needs a type and its reason.");
            }
            if (promotions.Exists(known => known.Type == type))
            {
                throw new ConfigurationException($"developmentCode.promotions names {type} twice.");
            }
            promotions.Add(new Promotion(type, reason));
        }
        return promotions.ToArray();
    }

    private static string Required(string? value, string field)
        => string.IsNullOrWhiteSpace(value) ? throw new ConfigurationException($"The rules file has no {field}.") : value.Trim();

    private static string[] Values(List<string>? values, string field)
    {
        if (values is null || values.Count == 0)
        {
            throw new ConfigurationException($"The rules file has no {field}.");
        }
        return values.ConvertAll(value => Required(value, field)).ToArray();
    }

    private static string[] Paths(List<string>? values, string field)
    {
        string[] paths = Values(values, field);
        return Array.ConvertAll(paths, path => ReleaseRules.RepositoryPath(path, field));
    }
}

/// <summary>The JSON form of release-rules.json. Only <see cref="ReleaseRules"/> reads it.</summary>
internal sealed class RulesFile
{
    public string? Description { get; set; }

    public List<AssemblyEntry>? DevelopmentAssemblies { get; set; }

    public DevelopmentCodeEntry? DevelopmentCode { get; set; }

    public PackageFilesEntry? PackageFiles { get; set; }

    public ConsolePackageFilesEntry? ConsolePackageFiles { get; set; }
}

/// <summary>The JSON form of a development assembly.</summary>
internal sealed class AssemblyEntry
{
    public string? Name { get; set; }

    public string? Asmdef { get; set; }
}

/// <summary>The JSON form of the development code rules.</summary>
internal sealed class DevelopmentCodeEntry
{
    public string? Description { get; set; }

    public string? DefineConstraint { get; set; }

    public string? AssetsFolder { get; set; }

    public string? MarkerText { get; set; }

    public List<string>? MarkerFolders { get; set; }

    public string? PlayFabAdapterFolder { get; set; }

    public string? PlayFabAdapterFilePrefix { get; set; }

    public string? ReleaseProfile { get; set; }

    public List<string>? ScannedAssemblyPrefixes { get; set; }

    public List<PromotionEntry>? Promotions { get; set; }
}

/// <summary>A type that leaves the development code on purpose: its name, without its namespace, and the reason.</summary>
internal sealed class Promotion
{
    public Promotion(string type, string reason)
    {
        Type = type;
        Reason = reason;
    }

    public string Type { get; }

    public string Reason { get; }
}

/// <summary>The JSON form of a promotion.</summary>
internal sealed class PromotionEntry
{
    public string? Type { get; set; }

    public string? Reason { get; set; }
}

/// <summary>The JSON form of the rules for the files of a package.</summary>
internal sealed class PackageFilesEntry
{
    public string? Description { get; set; }

    public List<RuleEntry>? Allow { get; set; }

    public List<RuleEntry>? Deny { get; set; }
}

/// <summary>The JSON form of the allow list of a console package. The deny rules of <see cref="PackageFilesEntry"/> apply to it too.</summary>
internal sealed class ConsolePackageFilesEntry
{
    public string? Description { get; set; }

    public List<RuleEntry>? Allow { get; set; }
}

/// <summary>The JSON form of a rule: a pattern and its reason.</summary>
internal sealed class RuleEntry
{
    public string? Pattern { get; set; }

    public string? Why { get; set; }
}

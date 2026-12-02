using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using UnityBuild.Assets;
using UnityBuild.Infrastructure;
using UnityBuild.Versioning;

namespace UnityBuild.Profiles;

internal enum BuildTarget
{
    Player,
    Editor,
}

internal sealed record DefineGroup(string Id, string Source, IReadOnlyList<string> Defines);

/// <summary>One define and the id of the group that supplies it. The group's source explains the define.</summary>
internal sealed record DefineEntry(string Name, string Group);

internal sealed record CompilerOptionSet(string LanguageVersion, IReadOnlyList<string> NoWarn, string Source);

internal sealed class BuildProfile
{
    // The player platforms that the build supports: the asmdef platform name and the plug-in platform.
    private static readonly Dictionary<string, PluginPlatform> PlayerPlatforms = new(StringComparer.Ordinal)
    {
        ["WindowsStandalone64"] = PluginPlatform.StandaloneWindows64,
    };

    public BuildProfile(string name, string description, BuildTarget target, string platform, bool optimize, bool inAll, string engineAssemblies, string? classLibrary, string apiLevel, string? editorOnlyApiLevel, IReadOnlyList<string> defineGroupIds, IReadOnlyList<string> packageSamples)
    {
        Name = name;
        Description = description;
        Target = target;
        Platform = platform;
        Optimize = optimize;
        InAll = inAll;
        EngineAssemblies = engineAssemblies;
        ClassLibrary = classLibrary;
        ApiLevel = apiLevel;
        EditorOnlyApiLevel = editorOnlyApiLevel ?? apiLevel;
        DefineGroupIds = defineGroupIds;
        PackageSamples = packageSamples;
    }

    public string Name { get; }

    public string Description { get; }

    public BuildTarget Target { get; }

    public bool IsEditor => Target == BuildTarget.Editor;

    /// <summary>The asmdef platform name of the player, or of the active build target in the Editor.</summary>
    public string Platform { get; }

    public bool Optimize { get; }

    /// <summary>False for a profile that compiles only when the command line names it. The profile "all" leaves it out.</summary>
    public bool InAll { get; }

    /// <summary>The folder of the UnityEngine (and, in the Editor, UnityEditor) reference assemblies, relative to Editor\Data.</summary>
    public string EngineAssemblies { get; }

    /// <summary>
    /// The class library that IL2CPP compiles into the player, relative to Editor\Data. Only player profiles have one. The
    /// build records its files for the allocation gate, which scans their method bodies.
    /// </summary>
    public string? ClassLibrary { get; }

    public string ApiLevel { get; }

    public string EditorOnlyApiLevel { get; }

    public IReadOnlyList<string> DefineGroupIds { get; }

    /// <summary>
    /// The packages whose samples this profile compiles, from the "samples" list of each package.json. Unity skips a
    /// package's Samples~ folder, so no other profile compiles them.
    /// </summary>
    public IReadOnlyList<string> PackageSamples { get; }

    /// <summary>The platform that plug-ins must support: the Editor itself, or the player platform.</summary>
    public PluginPlatform PluginPlatform => IsEditor ? PluginPlatform.Editor : PlayerPlatforms[Platform];

    public static bool IsSupportedPlatform(string platform)
    {
        return PlayerPlatforms.ContainsKey(platform);
    }

    /// <summary>In the Editor, assemblies whose only platform is the Editor use the Editor assemblies API level.</summary>
    public string ApiLevelFor(bool editorOnlyAssembly)
    {
        return IsEditor && editorOnlyAssembly ? EditorOnlyApiLevel : ApiLevel;
    }
}

/// <summary>The build profiles and their define sets, read from tools/unity-build/profiles.json (the single source).</summary>
internal sealed class ProfileSet
{
    public const string AllProfiles = "all";
    public const string UnityVersionGroupId = "unity-version";

    // Profile names become folder names under the output folder.
    private static readonly Regex ProfileName = new("^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant);

    private readonly Dictionary<string, DefineGroup> _groups;
    private readonly Dictionary<string, string> _apiLevelGroups;
    private readonly List<(int Major, int Minor)> _releaseLines;

    private ProfileSet(
        string status,
        string note,
        string unityVersionSource,
        List<(int Major, int Minor)> releaseLines,
        Dictionary<string, DefineGroup> groups,
        Dictionary<string, string> apiLevelGroups,
        DefineGroup compileOnly,
        DefineGroup editorOnlyAssembly,
        CompilerOptionSet compilerOptions,
        KitAssemblies kitAssemblies,
        WarningRule warningRule,
        IReadOnlyList<BuildProfile> profiles)
    {
        Status = status;
        Note = note;
        UnityVersionSource = unityVersionSource;
        _releaseLines = releaseLines;
        _groups = groups;
        _apiLevelGroups = apiLevelGroups;
        CompileOnly = compileOnly;
        EditorOnlyAssembly = editorOnlyAssembly;
        CompilerOptions = compilerOptions;
        KitAssemblies = kitAssemblies;
        WarningRule = warningRule;
        Profiles = profiles;
    }

    public string Status { get; }

    public string Note { get; }

    public string UnityVersionSource { get; }

    public DefineGroup CompileOnly { get; }

    public DefineGroup EditorOnlyAssembly { get; }

    public CompilerOptionSet CompilerOptions { get; }

    public KitAssemblies KitAssemblies { get; }

    /// <summary>The assemblies besides the PlayFab adapter's that must compile with zero warnings.</summary>
    public WarningRule WarningRule { get; }

    public IReadOnlyList<BuildProfile> Profiles { get; }

    public static ProfileSet Read(string path, IReadOnlyCollection<string> knownApiLevels)
    {
        using JsonDocument document = JsonFiles.Read(path);
        JsonElement root = JsonFiles.RequireObject(document.RootElement, path);

        JsonElement versionDefines = JsonFiles.RequireObject(Property(root, "unityVersionDefines", path), $"{path} unityVersionDefines");
        var releaseLines = new List<(int, int)>();
        foreach (string line in JsonFiles.GetStringArray(versionDefines, "releaseLines", path))
        {
            releaseLines.Add(ParseReleaseLine(line, path));
        }

        var groups = new Dictionary<string, DefineGroup>(StringComparer.Ordinal);
        foreach (JsonElement item in Property(root, "defineGroups", path).EnumerateArray())
        {
            DefineGroup group = ReadGroup(item, JsonFiles.RequireString(item, "id", path), path);
            if (group.Id == UnityVersionGroupId || !groups.TryAdd(group.Id, group))
            {
                throw new BuildConfigurationException($"{path}: the define group id '{group.Id}' is used twice or is reserved.");
            }
        }

        var apiLevelGroups = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonElement item in Property(root, "apiLevels", path).EnumerateArray())
        {
            string id = JsonFiles.RequireString(item, "id", path);
            string group = JsonFiles.RequireString(item, "defineGroup", path);
            if (!knownApiLevels.Contains(id) || !groups.ContainsKey(group))
            {
                throw new BuildConfigurationException($"{path}: API level '{id}' or its define group '{group}' is unknown. Known API levels: {string.Join(", ", knownApiLevels)}.");
            }
            apiLevelGroups[id] = group;
        }

        var profiles = new List<BuildProfile>();
        foreach (JsonElement item in Property(root, "profiles", path).EnumerateArray())
        {
            profiles.Add(ReadProfile(item, path, groups, apiLevelGroups));
        }

        JsonElement options = JsonFiles.RequireObject(Property(root, "compilerOptions", path), $"{path} compilerOptions");
        JsonElement kit = JsonFiles.RequireObject(Property(root, "playFabAdapterAssemblies", path), $"{path} playFabAdapterAssemblies");
        return new ProfileSet(
            JsonFiles.RequireString(root, "status", path),
            JsonFiles.RequireString(root, "note", path),
            JsonFiles.RequireString(versionDefines, "source", path),
            releaseLines,
            groups,
            apiLevelGroups,
            ReadGroup(Property(root, "compileOnlyDefines", path), "compile-only", path),
            ReadGroup(Property(root, "editorOnlyAssemblyDefines", path), "editor-only-assembly", path),
            new CompilerOptionSet(
                JsonFiles.RequireString(options, "languageVersion", path),
                JsonFiles.GetStringArray(options, "noWarn", path),
                JsonFiles.RequireString(options, "source", path)),
            new KitAssemblies(
                JsonFiles.RequireString(kit, "namePrefix", $"{path} playFabAdapterAssemblies"),
                JsonFiles.RequireString(kit, "source", $"{path} playFabAdapterAssemblies")),
            ReadWarningRule(root, path),
            profiles);
    }

    // The warning rule names at least one prefix, and no prefix is empty, so it never names every assembly by mistake.
    private static WarningRule ReadWarningRule(JsonElement root, string path)
    {
        string where = $"{path} warningRule";
        JsonElement rule = JsonFiles.RequireObject(Property(root, "warningRule", path), where);
        IReadOnlyList<string> prefixes = JsonFiles.GetStringArray(rule, "namePrefixes", where);
        if (prefixes.Count == 0 || prefixes.Any(prefix => prefix.Trim().Length == 0))
        {
            throw new BuildConfigurationException($"{where}: namePrefixes must name at least one prefix, and no prefix may be empty.");
        }
        return new WarningRule(prefixes, JsonFiles.RequireString(rule, "source", where));
    }

    public IReadOnlyList<BuildProfile> Select(string request)
    {
        if (request == AllProfiles)
        {
            return Profiles.Where(profile => profile.InAll).ToList();
        }
        foreach (BuildProfile profile in Profiles)
        {
            if (profile.Name == request)
            {
                return new[] { profile };
            }
        }
        var names = new List<string> { AllProfiles };
        names.AddRange(Profiles.Select(p => p.Name));
        throw new BuildConfigurationException($"Unknown profile '{request}'. Use one of: {string.Join(", ", names)}.");
    }

    /// <summary>Every group that can supply a define: the file's groups by id, then the Unity version group and the per-assembly groups.</summary>
    public IReadOnlyList<DefineGroup> AllGroups(UnityVersion unity)
    {
        var all = new List<DefineGroup>(_groups.Values.OrderBy(group => group.Id, StringComparer.Ordinal))
        {
            new(UnityVersionGroupId, UnityVersionSource, UnityVersionDefines(unity)),
            CompileOnly,
            EditorOnlyAssembly,
        };
        return all;
    }

    /// <summary>The defines that Unity sets for every assembly of one API level in a profile: profile groups, the API group, then the Unity version defines.</summary>
    public IReadOnlyList<DefineEntry> GlobalDefines(BuildProfile profile, string apiLevel, UnityVersion unity)
    {
        var entries = new List<DefineEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string groupId in profile.DefineGroupIds)
        {
            Add(entries, seen, _groups[groupId]);
        }
        Add(entries, seen, _groups[_apiLevelGroups[apiLevel]]);
        Add(entries, seen, new DefineGroup(UnityVersionGroupId, UnityVersionSource, UnityVersionDefines(unity)));
        return entries;
    }

    public IReadOnlyList<string> UnityVersionDefines(UnityVersion unity)
    {
        if (!_releaseLines.Contains((unity.Major, unity.Minor)))
        {
            throw new BuildConfigurationException($"profiles.json has no release line {unity.Major}.{unity.Minor}. Add it to unityVersionDefines.releaseLines for Unity {unity}.");
        }
        var defines = new List<string>
        {
            $"UNITY_{unity.Major}",
            $"UNITY_{unity.Major}_{unity.Minor}",
            $"UNITY_{unity.Major}_{unity.Minor}_{unity.Revision}",
        };
        foreach ((int major, int minor) in _releaseLines)
        {
            if (major < unity.Major || (major == unity.Major && minor <= unity.Minor))
            {
                defines.Add($"UNITY_{major}_{minor}_OR_NEWER");
            }
        }
        return defines;
    }

    private static void Add(List<DefineEntry> entries, HashSet<string> seen, DefineGroup group)
    {
        foreach (string define in group.Defines)
        {
            if (seen.Add(define))
            {
                entries.Add(new DefineEntry(define, group.Id));
            }
        }
    }

    private static JsonElement Property(JsonElement root, string name, string path)
    {
        if (!root.TryGetProperty(name, out JsonElement value))
        {
            throw new BuildConfigurationException($"{path}: '{name}' is missing.");
        }
        return value;
    }

    private static DefineGroup ReadGroup(JsonElement item, string id, string path)
    {
        JsonFiles.RequireObject(item, $"{path} {id}");
        return new DefineGroup(id, JsonFiles.RequireString(item, "source", path), JsonFiles.GetStringArray(item, "defines", path));
    }

    private static (int, int) ParseReleaseLine(string line, string path)
    {
        string[] parts = line.Split('.');
        if (parts.Length != 2
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int major)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int minor))
        {
            throw new BuildConfigurationException($"{path}: release line '{line}' must look like '6000.3'.");
        }
        return (major, minor);
    }

    private static BuildProfile ReadProfile(JsonElement item, string path, Dictionary<string, DefineGroup> groups, Dictionary<string, string> apiLevelGroups)
    {
        string name = JsonFiles.RequireString(item, "name", path);
        string source = $"{path} profile '{name}'";
        if (!ProfileName.IsMatch(name) || name == AllProfiles)
        {
            throw new BuildConfigurationException($"{source}: a profile name uses lowercase letters, digits and single hyphens, and it is not '{AllProfiles}'.");
        }
        string targetText = JsonFiles.RequireString(item, "target", source);
        BuildTarget target = targetText switch
        {
            "player" => BuildTarget.Player,
            "editor" => BuildTarget.Editor,
            _ => throw new BuildConfigurationException($"{source}: target must be 'player' or 'editor'."),
        };
        string platform = JsonFiles.RequireString(item, "platform", source);
        if (!BuildProfile.IsSupportedPlatform(platform))
        {
            throw new BuildConfigurationException($"{source}: platform '{platform}' is not supported.");
        }
        string apiLevel = JsonFiles.RequireString(item, "apiLevel", source);
        string? editorOnlyApiLevel = JsonFiles.GetString(item, "editorOnlyApiLevel", source);
        foreach (string level in new[] { apiLevel, editorOnlyApiLevel ?? apiLevel })
        {
            if (!apiLevelGroups.ContainsKey(level))
            {
                throw new BuildConfigurationException($"{source}: API level '{level}' is not in apiLevels.");
            }
        }
        IReadOnlyList<string> groupIds = JsonFiles.GetStringArray(item, "defineGroups", source);
        foreach (string groupId in groupIds)
        {
            if (!groups.ContainsKey(groupId))
            {
                throw new BuildConfigurationException($"{source}: define group '{groupId}' does not exist.");
            }
        }
        if (!item.TryGetProperty("optimize", out JsonElement optimize) || optimize.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw new BuildConfigurationException($"{source}: 'optimize' must be true or false.");
        }
        bool inAll = true;
        if (item.TryGetProperty("inAll", out JsonElement inAllValue))
        {
            if (inAllValue.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                throw new BuildConfigurationException($"{source}: 'inAll' must be true or false.");
            }
            inAll = inAllValue.GetBoolean();
        }
        string? classLibrary = JsonFiles.GetString(item, "classLibrary", source);
        if (classLibrary is not null && target != BuildTarget.Player)
        {
            throw new BuildConfigurationException($"{source}: only a player profile has a 'classLibrary'. IL2CPP compiles it into the player.");
        }
        return new BuildProfile(
            name,
            JsonFiles.RequireString(item, "description", source),
            target,
            platform,
            optimize.GetBoolean(),
            inAll,
            JsonFiles.RequireString(item, "engineAssemblies", source),
            classLibrary,
            apiLevel,
            editorOnlyApiLevel,
            groupIds,
            JsonFiles.GetStringArray(item, "packageSamples", source));
    }
}

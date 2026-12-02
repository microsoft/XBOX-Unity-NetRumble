// The kinds of release player that the checks of the files and of the build judge: the Windows player of a PC package and the console player of a console package.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Xml;

namespace ReleaseCheck;

/// <summary>
/// One kind of release player: the allow list of its package, and the check of its build manifest and of the files that the
/// manifest names, which gives the place of the player's IL2CPP metadata for check (e).
/// </summary>
internal interface IPlayerProfile
{
    /// <summary>The name of the check of the files of the package, for the summary.</summary>
    string FilesCheckName { get; }

    /// <summary>The name of the check of the build, for the summary.</summary>
    string BuildCheckName { get; }

    /// <summary>The allow list of the package: each file of the package must match one of these rules.</summary>
    IReadOnlyList<PathRule> AllowedFiles { get; }

    /// <summary>
    /// Check (d) of the output folder of a release build: its build manifest, and the files that the manifest names. Adds a
    /// problem for each development option, and returns the path of the player's IL2CPP metadata, or "" when the check
    /// cannot go on.
    /// </summary>
    string CheckBuild(string buildFolder, List<string> problems);
}

/// <summary>The choice of the kind of release player on the command line: "--profile pc", the default, or "--profile console".</summary>
internal static class PlayerProfiles
{
    /// <summary>The option that names the kind of release player.</summary>
    public const string ProfileOption = "--profile";

    /// <summary>The options of the profile, for the usage text.</summary>
    public const string Usage = "[--profile pc|console]";

    private const string PcName = "pc";
    private const string ConsoleName = "console";

    /// <summary>The profile that the command line names, or the PC profile when it names none.</summary>
    public static IPlayerProfile FromCommandLine(CommandLine commandLine, ReleaseRules rules)
    {
        string name = commandLine.Optional(ProfileOption) ?? PcName;
        return name switch
        {
            PcName => new PcPlayerProfile(rules.AllowedFiles),
            ConsoleName => new ConsolePlayerProfile(rules.ConsoleAllowedFiles
                ?? throw new ConfigurationException("The rules file has no consolePackageFiles, so the check has no console profile.")),
            _ => throw new ConfigurationException($"{ProfileOption} must be {PcName} or {ConsoleName}."),
        };
    }
}

/// <summary>
/// The Windows player of a PC package: the output folder of NetRumble.Editor.Build.ReleaseBuild, with the build manifest
/// release-build.json and the player in its folder "player".
/// </summary>
internal sealed class PcPlayerProfile : IPlayerProfile
{
    private const string ManifestKind = "NetRumble release build";
    private const int ManifestSchema = 4;

    public PcPlayerProfile(IReadOnlyList<PathRule> allowedFiles)
    {
        AllowedFiles = allowedFiles;
    }

    public string FilesCheckName => "Package file check";

    public string BuildCheckName => "Release check of the build, (d) and (e)";

    public IReadOnlyList<PathRule> AllowedFiles { get; }

    public string CheckBuild(string buildFolder, List<string> problems)
    {
        JsonElement manifest = BuildManifest.Read(buildFolder);

        if (BuildManifest.Text(manifest, "kind") != ManifestKind || BuildManifest.Integer(manifest, "schemaVersion") != ManifestSchema)
        {
            problems.Add($"(d) {BuildManifest.FileName} is not the manifest of a NetRumble release build with schema version {ManifestSchema}.");
            return string.Empty;
        }

        BuildManifest.CheckDevelopmentOptions(manifest, problems);

        string playerFolder = BuildManifest.Text(manifest, "playerFolder") ?? string.Empty;
        string executable = BuildManifest.Text(manifest, "executable") ?? string.Empty;
        if (!BuildManifest.IsPlainName(playerFolder) || !BuildManifest.IsPlainName(executable) || !executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            problems.Add($"(d) {BuildManifest.FileName} names a player folder or an executable that is not a plain name.");
            return string.Empty;
        }

        // Unity names the data folder after the executable: XBOX-Unity-NetRumble.exe has XBOX-Unity-NetRumble_Data.
        string dataFolder = Path.GetFileNameWithoutExtension(executable) + "_Data";
        return Path.Combine(buildFolder, playerFolder, dataFolder, "il2cpp_data", "Metadata", "global-metadata.dat");
    }
}

/// <summary>
/// The console player of a console package for XBOX Series X|S: the output folder of
/// NetRumble.Editor.Build.ConsoleReleaseBuild, with the build manifest release-build.json and the player in its folder
/// "player", whose folder Loose is the layout of the package.
/// </summary>
/// <remarks>
/// <para>
/// Check (d) has the rules of the Windows player, and four more. The Build Type of Unity's console module is the Master
/// Player: the module takes the player from that Build Type, whatever the options of the build say. The executable of the
/// layout is that player: Unity's console module copies it from the variation of the Build Type, and the debug directory
/// of the Master Player names its symbols GameCoreScarlettPlayerNoDevelopment_Master.pdb, where the Development Player
/// names GameCoreScarlettPlayer_Release.pdb (Variations/master and Variations/release of the module of Unity 6000.3.24f1).
/// The game configuration of the layout, which Microsoft GDK Tools for XBOX writes, has no DevelopmentOnly element with
/// content: the tools add the debug ports to it when one of the Editor's development build settings is on. The Game Config
/// editor of Unity's GDK tools writes an empty element on each save, and an empty element holds no development property. And it names the
/// executable for XBOX Series X|S with no IsDevOnly, which the Submission Validator fails.
/// </para>
/// <para>
/// Unity's console module keeps IL2CPP's metadata in Data/Native/Data/Metadata of the layout (the console players of
/// Unity 6000.3.24f1).
/// </para>
/// </remarks>
internal sealed class ConsolePlayerProfile : IPlayerProfile
{
    private const string ManifestKind = "NetRumble console release build";
    private const int ManifestSchema = 4;
    private const string BuildTarget = "GameCoreXboxSeries";
    private const string MasterBuildType = "Master";

    // The names of Unity's build target of XBOX Series X|S. The build report of a console release build names the value
    // 42 by its first name, GameCoreScarlett, and the Editor names it GameCoreXboxSeries.
    private static readonly string[] BuildTargetNames = { "GameCoreScarlett", BuildTarget };
    private const string DeviceFamily = "Scarlett";
    private const string GameConfigFile = "MicrosoftGame.config";
    private const string MasterPlayerSymbols = "PlayerNoDevelopment_Master.pdb";

    public ConsolePlayerProfile(IReadOnlyList<PathRule> allowedFiles)
    {
        AllowedFiles = allowedFiles;
    }

    public string FilesCheckName => "Console package file check";

    public string BuildCheckName => "Release check of the console build, (d) and (e)";

    public IReadOnlyList<PathRule> AllowedFiles { get; }

    public string CheckBuild(string buildFolder, List<string> problems)
    {
        JsonElement manifest = BuildManifest.Read(buildFolder);

        if (BuildManifest.Text(manifest, "kind") != ManifestKind || BuildManifest.Integer(manifest, "schemaVersion") != ManifestSchema)
        {
            problems.Add($"(d) {BuildManifest.FileName} is not the manifest of a NetRumble console release build with schema version {ManifestSchema}.");
            return string.Empty;
        }

        BuildManifest.CheckDevelopmentOptions(manifest, problems);

        string target = BuildManifest.Text(manifest, "buildTarget") ?? string.Empty;
        if (Array.IndexOf(BuildTargetNames, target) < 0)
        {
            problems.Add($"(d) {BuildManifest.FileName} names the build target '{Shown(target)}'. The console profile checks a player of XBOX Series X|S, {BuildTarget}.");
        }

        string buildType = BuildManifest.Text(manifest, "consoleBuildType") ?? string.Empty;
        if (buildType != MasterBuildType)
        {
            problems.Add($"(d) Unity's console module built the player of the Build Type '{Shown(buildType)}', so it is not a release build. A console release player is the {MasterBuildType} Player.");
        }

        string playerFolder = BuildManifest.Text(manifest, "playerFolder") ?? string.Empty;
        string layoutFolder = BuildManifest.Text(manifest, "layoutFolder") ?? string.Empty;
        string executable = BuildManifest.Text(manifest, "executable") ?? string.Empty;
        if (!BuildManifest.IsPlainName(playerFolder) || !BuildManifest.IsPlainName(layoutFolder) || !BuildManifest.IsPlainName(executable)
            || !executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            problems.Add($"(d) {BuildManifest.FileName} names a player folder, a layout folder or an executable that is not a plain name.");
            return string.Empty;
        }

        string layout = Path.Combine(buildFolder, playerFolder, layoutFolder);
        CheckExecutable(Path.Combine(layout, executable), problems);
        CheckGameConfig(Path.Combine(layout, GameConfigFile), executable, problems);
        return Path.Combine(layout, "Data", "Native", "Data", "Metadata", "global-metadata.dat");
    }

    // The executable of the layout is the Master Player, by the symbols that its debug directory names.
    private static void CheckExecutable(string path, List<string> problems)
    {
        string symbols = SymbolsOf(path);
        if (!symbols.EndsWith(MasterPlayerSymbols, StringComparison.OrdinalIgnoreCase))
        {
            problems.Add($"(d) The executable of the layout is not Unity's {MasterBuildType} Player: its debug directory names the symbols '{Shown(symbols)}', and the {MasterBuildType} Player names *{MasterPlayerSymbols}.");
        }
    }

    // The file name of the symbols that the CodeView entry of a PE file's debug directory names, or "" when it has none.
    private static string SymbolsOf(string path)
    {
        using FileStream stream = File.OpenRead(path);
        using var reader = new PEReader(stream);
        try
        {
            foreach (DebugDirectoryEntry entry in reader.ReadDebugDirectory())
            {
                if (entry.Type == DebugDirectoryEntryType.CodeView)
                {
                    return Path.GetFileName(reader.ReadCodeViewDebugDirectoryData(entry).Path);
                }
            }
        }
        catch (BadImageFormatException)
        {
            return string.Empty;
        }
        return string.Empty;
    }

    // The game configuration of the layout: no development-only part, and the executable for XBOX Series X|S.
    private static void CheckGameConfig(string path, string executable, List<string> problems)
    {
        XmlDocument config = ReadXml(path);
        XmlElement? game = config.DocumentElement;
        if (game is null || game.LocalName != "Game")
        {
            problems.Add($"(d) The {GameConfigFile} of the layout has no Game element.");
            return;
        }

        if (Children(game, "DevelopmentOnly").Exists(HasContent))
        {
            problems.Add($"(d) The {GameConfigFile} of the layout has a DevelopmentOnly element with content, the development-only properties of a console such as its debug ports. A release package has none: Microsoft GDK Tools for XBOX adds them when one of the Editor's development build settings is on.");
        }

        bool named = false;
        foreach (XmlElement list in Children(game, "ExecutableList"))
        {
            foreach (XmlElement entry in Children(list, "Executable"))
            {
                if (string.Equals(entry.GetAttribute("IsDevOnly").Trim(), "true", StringComparison.OrdinalIgnoreCase))
                {
                    problems.Add($"(d) The {GameConfigFile} of the layout names a development-only executable (IsDevOnly). The Submission Validator fails a package with one.");
                }

                named |= string.Equals(entry.GetAttribute("Name"), executable, StringComparison.OrdinalIgnoreCase)
                    && entry.GetAttribute("TargetDeviceFamily") == DeviceFamily;
            }
        }

        if (!named)
        {
            problems.Add($"(d) The {GameConfigFile} of the layout names no executable {executable} for XBOX Series X|S (TargetDeviceFamily {DeviceFamily}).");
        }
    }

    // The game configuration is a file of the build, but the reader still refuses a DTD and never fetches a file.
    private static XmlDocument ReadXml(string path)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        var document = new XmlDocument { XmlResolver = null };
        try
        {
            using XmlReader reader = XmlReader.Create(path, settings);
            document.Load(reader);
        }
        catch (XmlException e)
        {
            throw new ConfigurationException($"The {GameConfigFile} of the layout is not valid XML: {e.Message}");
        }
        return document;
    }

    private static bool HasContent(XmlElement element) => element.InnerXml.Trim().Length > 0;

    private static List<XmlElement> Children(XmlElement parent, string localName)
    {
        var children = new List<XmlElement>();
        foreach (XmlNode node in parent.ChildNodes)
        {
            if (node is XmlElement element && element.LocalName == localName)
            {
                children.Add(element);
            }
        }
        return children;
    }

    // A value of the manifest in a problem: a short text of letters, digits and few signs, or a fixed word, so a problem never
    // repeats a long or odd text from a file.
    private static string Shown(string value)
        => value.Length > 0 && value.Length <= 40 && value.IndexOfAny(new[] { '\r', '\n', '\'' }) < 0 ? value : "(another value)";
}

/// <summary>
/// The build manifest of a release build, release-build.json: the reads that both kinds of release player share, and the
/// rule of the development options.
/// </summary>
internal static class BuildManifest
{
    /// <summary>The file name of the build manifest in the output folder of a release build.</summary>
    public const string FileName = "release-build.json";

    // The flags of the build manifest, and the names of the build options that they stand for.
    private static readonly (string Flag, string Option)[] DevelopmentFlags =
    {
        ("developmentBuild", "Development"),
        ("scriptDebugging", "AllowDebugging"),
        ("profilerConnection", "ConnectWithProfiler"),
        ("deepProfiling", "EnableDeepProfilingSupport"),
    };

    /// <summary>Reads the build manifest of <paramref name="buildFolder"/>.</summary>
    public static JsonElement Read(string buildFolder)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(buildFolder, FileName)));
            return document.RootElement.Clone();
        }
        catch (JsonException e)
        {
            throw new ConfigurationException($"{FileName} is not valid JSON: {e.Message}");
        }
    }

    /// <summary>Adds a problem for each flag of a development option that the manifest lacks or holds, in its flags or in its build options.</summary>
    public static void CheckDevelopmentOptions(JsonElement manifest, List<string> problems)
    {
        string options = Text(manifest, "buildOptions") ?? string.Empty;
        var optionNames = new HashSet<string>(options.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
        foreach ((string flag, string option) in DevelopmentFlags)
        {
            if (!manifest.TryGetProperty(flag, out JsonElement value) || (value.ValueKind != JsonValueKind.False && value.ValueKind != JsonValueKind.True))
            {
                problems.Add($"(d) {FileName} has no flag {flag}.");
            }
            else if (value.ValueKind == JsonValueKind.True || optionNames.Contains(option))
            {
                problems.Add($"(d) The build used the option {option} ({flag}), so it is not a release build.");
            }
        }
    }

    public static bool IsPlainName(string name)
        => name.Length > 0 && name != "." && name != ".." && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    public static string? Text(JsonElement element, string property)
        => element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public static int Integer(JsonElement element, string property)
        => element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : -1;
}

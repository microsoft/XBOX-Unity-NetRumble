using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace UnityBuild.Assets;

/// <summary>The parts of a Unity .meta file that the build needs: the asset GUID and the plug-in import settings.</summary>
internal sealed class MetaFile
{
    private static readonly Regex GuidLine = new(@"^guid:[ \t]*([0-9a-fA-F]{32})[ \t]*\r?$", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    private MetaFile(string? guid, PluginImporterSettings? plugin)
    {
        Guid = guid;
        Plugin = plugin;
    }

    public string? Guid { get; }

    /// <summary>Null when the .meta file has no PluginImporter section.</summary>
    public PluginImporterSettings? Plugin { get; }

    /// <summary>Reads "&lt;asset&gt;.meta". Returns null when the .meta file does not exist.</summary>
    public static MetaFile? TryRead(string assetFullPath)
    {
        string text;
        try
        {
            text = File.ReadAllText(assetFullPath + ".meta");
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        Match guid = GuidLine.Match(text);
        return new MetaFile(guid.Success ? guid.Groups[1].Value.ToLowerInvariant() : null, PluginImporterSettings.TryParse(text));
    }
}

/// <summary>A plug-in platform as it appears in PluginImporter platformData and in "Exclude" settings.</summary>
internal sealed record PluginPlatform(string Group, string Name, string ExcludeKey)
{
    public static readonly PluginPlatform Editor = new("Editor", "Editor", "Editor");

    public static readonly PluginPlatform StandaloneWindows64 = new("Standalone", "Win64", "Win64");
}

/// <summary>
/// PluginImporter settings (serializedVersion 2, the "- first: / second:" list form). With "Any Platform" on,
/// a platform is compatible unless the Any entry excludes it ("Exclude Win64: 1"). With "Any Platform" off,
/// only platforms whose own entry has "enabled: 1" are compatible.
/// </summary>
internal sealed class PluginImporterSettings
{
    private static readonly Regex KeyValue = new(@"^\s*(?<key>'[^']*'|[^:]*):[ \t]*(?<value>.*?)[ \t]*$", RegexOptions.CultureInvariant);

    private readonly List<PlatformEntry> _platforms = new();
    private readonly Dictionary<string, bool> _excludes = new(StringComparer.Ordinal);
    private readonly List<string> _defineConstraints = new();

    private PluginImporterSettings()
    {
    }

    public bool IsExplicitlyReferenced { get; private set; }

    public IReadOnlyList<string> DefineConstraints => _defineConstraints;

    /// <summary>False when the platformData section has a form that the build does not read.</summary>
    public bool Understood { get; private set; } = true;

    public static PluginImporterSettings Default()
    {
        var settings = new PluginImporterSettings();
        settings._platforms.Add(new PlatformEntry("Any", string.Empty, true));
        return settings;
    }

    public static PluginImporterSettings? TryParse(string metaText)
    {
        string[] lines = metaText.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        int start = Array.FindIndex(lines, line => line.TrimEnd() == "PluginImporter:");
        if (start < 0)
        {
            return null;
        }
        var settings = new PluginImporterSettings();
        for (int i = start + 1; i < lines.Length; i++)
        {
            string trimmed = lines[i].Trim();
            if (trimmed.StartsWith("isExplicitlyReferenced:", StringComparison.Ordinal))
            {
                settings.IsExplicitlyReferenced = Value(trimmed) == "1";
            }
            else if (trimmed.StartsWith("defineConstraints:", StringComparison.Ordinal))
            {
                i = settings.ReadDefineConstraints(lines, i);
            }
            else if (trimmed == "platformData:")
            {
                i = settings.ReadPlatformData(lines, i);
            }
        }
        return settings;
    }

    public bool IsCompatibleWith(PluginPlatform platform)
    {
        if (!Understood)
        {
            return false;
        }
        bool anyPlatform = _platforms.Exists(p => p.Group == "Any" && p.Name.Length == 0 && p.Enabled);
        if (anyPlatform)
        {
            return !(_excludes.TryGetValue(platform.ExcludeKey, out bool excluded) && excluded);
        }
        return _platforms.Exists(p => p.Group == platform.Group && p.Name == platform.Name && p.Enabled);
    }

    private static string Value(string trimmedLine)
    {
        int colon = trimmedLine.IndexOf(':', StringComparison.Ordinal);
        return trimmedLine[(colon + 1)..].Trim();
    }

    private static int Indent(string line)
    {
        int count = 0;
        while (count < line.Length && line[count] == ' ')
        {
            count++;
        }
        return count;
    }

    private static string Unquote(string text)
    {
        return text.Length >= 2 && text[0] == '\'' && text[^1] == '\'' ? text[1..^1] : text;
    }

    private int ReadDefineConstraints(string[] lines, int index)
    {
        string inline = Value(lines[index].Trim());
        if (inline.StartsWith('['))
        {
            foreach (string item in inline.Trim('[', ']').Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                _defineConstraints.Add(Unquote(item));
            }
            return index;
        }
        int keyIndent = Indent(lines[index]);
        int i = index + 1;
        while (i < lines.Length && Indent(lines[i]) >= keyIndent && lines[i].TrimStart().StartsWith("- ", StringComparison.Ordinal))
        {
            _defineConstraints.Add(Unquote(lines[i].TrimStart()[2..].Trim()));
            i++;
        }
        return i - 1;
    }

    private int ReadPlatformData(string[] lines, int index)
    {
        int keyIndent = Indent(lines[index]);
        int i = index + 1;
        if (i >= lines.Length || !lines[i].TrimStart().StartsWith("- first:", StringComparison.Ordinal))
        {
            Understood = false;
            return index;
        }
        PlatformEntry? current = null;
        bool inSettings = false;
        for (; i < lines.Length; i++)
        {
            string line = lines[i];
            string trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }
            if (Indent(line) <= keyIndent && !trimmed.StartsWith("- ", StringComparison.Ordinal))
            {
                break;
            }
            if (trimmed.StartsWith("- first:", StringComparison.Ordinal))
            {
                current = ReadPlatformKey(lines, ++i);
                _platforms.Add(current);
                inSettings = false;
                continue;
            }
            if (current is null)
            {
                continue;
            }
            if (trimmed.StartsWith("enabled:", StringComparison.Ordinal))
            {
                current.Enabled = Value(trimmed) == "1";
            }
            else if (trimmed.StartsWith("settings:", StringComparison.Ordinal))
            {
                inSettings = true;
            }
            else if (inSettings && current.Group.Length == 0 && current.Name == "Any" && trimmed.StartsWith("Exclude ", StringComparison.Ordinal))
            {
                Match pair = KeyValue.Match(trimmed);
                _excludes[pair.Groups["key"].Value["Exclude ".Length..]] = pair.Groups["value"].Value == "1";
            }
        }
        return i - 1;
    }

    private PlatformEntry ReadPlatformKey(string[] lines, int index)
    {
        if (index >= lines.Length)
        {
            Understood = false;
            return new PlatformEntry(string.Empty, string.Empty, false);
        }
        Match pair = KeyValue.Match(lines[index]);
        if (!pair.Success)
        {
            Understood = false;
            return new PlatformEntry(string.Empty, string.Empty, false);
        }
        return new PlatformEntry(Unquote(pair.Groups["key"].Value.Trim()), Unquote(pair.Groups["value"].Value.Trim()), false);
    }

    private sealed class PlatformEntry
    {
        public PlatformEntry(string group, string name, bool enabled)
        {
            Group = group;
            Name = name;
            Enabled = enabled;
        }

        public string Group { get; }

        public string Name { get; }

        public bool Enabled { get; set; }
    }
}

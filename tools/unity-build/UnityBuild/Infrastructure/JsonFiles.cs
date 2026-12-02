using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace UnityBuild.Infrastructure;

/// <summary>Reads the JSON files of Unity projects, packages and the tool. Unity accepts comments and trailing commas, so the reader does too.</summary>
internal static class JsonFiles
{
    private static readonly JsonDocumentOptions Options = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Returns null when the file or its folder does not exist.</summary>
    public static JsonDocument? TryRead(string path)
    {
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
        return Parse(text, path);
    }

    public static JsonDocument Read(string path)
    {
        return TryRead(path) ?? throw new BuildConfigurationException($"File not found: {path}");
    }

    public static JsonDocument Parse(string text, string source)
    {
        try
        {
            return JsonDocument.Parse(text, Options);
        }
        catch (JsonException e)
        {
            throw new BuildConfigurationException($"{source} is not valid JSON: {e.Message}", e);
        }
    }

    public static JsonElement RequireObject(JsonElement element, string source)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new BuildConfigurationException($"{source}: expected a JSON object.");
        }
        return element;
    }

    public static string? GetString(JsonElement obj, string name, string source)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }
        if (value.ValueKind != JsonValueKind.String)
        {
            throw new BuildConfigurationException($"{source}: '{name}' must be a string.");
        }
        return value.GetString();
    }

    public static string RequireString(JsonElement obj, string name, string source)
    {
        string? value = GetString(obj, name, source);
        if (string.IsNullOrEmpty(value))
        {
            throw new BuildConfigurationException($"{source}: '{name}' is missing or empty.");
        }
        return value;
    }

    public static bool GetBool(JsonElement obj, string name, bool defaultValue, string source)
    {
        if (!obj.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            return defaultValue;
        }
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new BuildConfigurationException($"{source}: '{name}' must be true or false."),
        };
    }

    public static IReadOnlyList<string> GetStringArray(JsonElement obj, string name, string source)
    {
        var result = new List<string>();
        if (!obj.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            return result;
        }
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new BuildConfigurationException($"{source}: '{name}' must be an array.");
        }
        foreach (JsonElement item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                throw new BuildConfigurationException($"{source}: every item of '{name}' must be a string.");
            }
            result.Add(item.GetString() ?? string.Empty);
        }
        return result;
    }

    /// <summary>Reads an object of string values, such as "dependencies", in file order.</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> GetStringMap(JsonElement obj, string name, string source)
    {
        var result = new List<KeyValuePair<string, string>>();
        if (!obj.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            return result;
        }
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new BuildConfigurationException($"{source}: '{name}' must be an object.");
        }
        foreach (JsonProperty property in value.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.String)
            {
                throw new BuildConfigurationException($"{source}: '{name}.{property.Name}' must be a string.");
            }
            result.Add(new KeyValuePair<string, string>(property.Name, property.Value.GetString() ?? string.Empty));
        }
        return result;
    }
}

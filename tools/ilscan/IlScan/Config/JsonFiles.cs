using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace IlScan.Config;

/// <summary>Loads the JSON input files; any read or parse error stops the scan.</summary>
public static class JsonFiles
{
    private static readonly JsonSerializerOptions Lenient = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions Strict = new(Lenient)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>Unknown properties are ignored.</summary>
    public static T Load<T>(string path) => Parse<T>(path, Lenient);

    /// <summary>An unknown property is an error, so a misspelled field cannot silently change the meaning of the file.</summary>
    public static T LoadStrict<T>(string path) => Parse<T>(path, Strict);

    private static T Parse<T>(string path, JsonSerializerOptions options)
    {
        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ScanException($"Cannot read {path}: {ex.Message}");
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json, options) ?? throw new ScanException($"{path} is empty.");
        }
        catch (JsonException ex)
        {
            throw new ScanException($"{path} is not valid: {ex.Message}");
        }
    }
}

using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace UnityBuild.Infrastructure;

/// <summary>
/// Decides whether a value from a project or package file can be one file or folder name. The build checks such a
/// value where it reads it, before the value becomes part of a path that the build writes.
/// </summary>
internal static class FileNames
{
    // Windows reserves these device names in any case, also with an extension ("Naming Files, Paths, and Namespaces").
    private static readonly Regex ReservedDeviceName = new(@"^(?:CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly char[] Separators = { '/', '\\', ':' };
    private static readonly JsonSerializerOptions DisplayOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>A value from a file in quotes, with control characters escaped, so that a message or log line shows it safely.</summary>
    public static string Display(string value)
    {
        return JsonSerializer.Serialize(value, DisplayOptions);
    }

    /// <summary>Why <paramref name="name"/> cannot be one file or folder name; null when it can.</summary>
    public static string? Problem(string name)
    {
        if (name.Length == 0)
        {
            return "it is empty";
        }
        if (name is "." or "..")
        {
            return $"'{name}' names a folder";
        }
        if (name.IndexOfAny(Separators) >= 0)
        {
            return "it contains '/', '\\' or ':'";
        }
        int invalid = name.IndexOfAny(Path.GetInvalidFileNameChars());
        if (invalid >= 0)
        {
            return $"it contains the character U+{(int)name[invalid]:X4}, which a file name cannot hold";
        }
        if (char.IsWhiteSpace(name[0]) || char.IsWhiteSpace(name[^1]))
        {
            return "it starts or ends with white space";
        }
        if (name.EndsWith('.'))
        {
            return "it ends with a dot, which Windows removes";
        }
        string baseName = name.Split('.')[0].TrimEnd(' ');
        return ReservedDeviceName.IsMatch(baseName) ? $"Windows reserves the device name '{baseName}'" : null;
    }
}

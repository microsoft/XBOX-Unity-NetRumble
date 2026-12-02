using System.Text.Encodings.Web;
using System.Text.Json;
using IlScan;

namespace AllocGate.Config;

/// <summary>The errors of binding a build result to the files that the gate reads. Each one stops the gate with exit code 2.</summary>
internal static class BindingErrors
{
    private const string Rebuild = "Rebuild with tools/build.ps1.";
    private static readonly JsonSerializerOptions DisplayOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The result does not describe the files: it is stale, foreign or changed. A new build writes a matching one.</summary>
    public static ScanException Mismatch(string message) => new($"{message} {Rebuild}");

    /// <summary>A value from the result in quotes, with control characters escaped, so that a message shows it safely.</summary>
    public static string Display(string? value) => JsonSerializer.Serialize(value, DisplayOptions);
}

using System;
using System.Collections.Generic;
using System.Text.Json;
using UnityBuild.Infrastructure;
using UnityBuild.Versioning;

namespace UnityBuild.Packages;

/// <summary>
/// The Editor manifest, Editor\Data\Resources\PackageManager\Editor\manifest.json. Its "minimumVersion" values
/// raise lower indirect requests (UPM server, lib/private/dependencies/version-resolution.js).
/// </summary>
internal sealed class EditorPackageMetadata
{
    private readonly Dictionary<string, SemVersion> _minimumVersions;

    private EditorPackageMetadata(Dictionary<string, SemVersion> minimumVersions)
    {
        _minimumVersions = minimumVersions;
    }

    public static EditorPackageMetadata Read(string path)
    {
        using JsonDocument document = JsonFiles.Read(path);
        JsonElement root = JsonFiles.RequireObject(document.RootElement, path);
        var minimums = new Dictionary<string, SemVersion>(StringComparer.Ordinal);
        if (root.TryGetProperty("packages", out JsonElement packages) && packages.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty package in packages.EnumerateObject())
            {
                string? minimum = JsonFiles.GetString(package.Value, "minimumVersion", $"{path} packages.{package.Name}");
                if (minimum is not null && SemVersion.TryParse(minimum, allowPartial: false, out SemVersion version))
                {
                    minimums[package.Name] = version;
                }
            }
        }
        return new EditorPackageMetadata(minimums);
    }

    public bool TryGetMinimumVersion(string name, out SemVersion minimum)
    {
        return _minimumVersions.TryGetValue(name, out minimum);
    }
}

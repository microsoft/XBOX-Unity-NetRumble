using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using UnityBuild.Infrastructure;
using UnityBuild.Versioning;

namespace UnityBuild.Packages;

internal sealed record RegistryVersion(
    string Name,
    string Version,
    IReadOnlyList<KeyValuePair<string, string>> Dependencies,
    string TarballUrl,
    string Sha1);

internal sealed record VerifiedTarball(string Path, string Sha1, string Origin);

/// <summary>
/// Reads package metadata from the Unity registry and gets verified package tarballs. Metadata and downloads are cached,
/// so a second run works offline. Every tarball, bundled or downloaded, must match the SHA-1 in the registry metadata.
/// </summary>
internal sealed class RegistryClient : IDisposable
{
    public const string RegistryUrl = "https://packages.unity.com";
    private const string TarballExtension = ".tgz";
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes(10);

    private readonly HttpClient _http = new() { Timeout = RequestTimeout };
    private readonly OutputRoot _cacheDir;
    private readonly string _bundledDir;
    private readonly RetryingFileSystem _fileSystem;
    private readonly Dictionary<string, JsonDocument> _metadata = new(StringComparer.Ordinal);

    public RegistryClient(OutputRoot cacheDir, string bundledDir, RetryingFileSystem fileSystem)
    {
        _cacheDir = cacheDir;
        _bundledDir = bundledDir;
        _fileSystem = fileSystem;
        FileWriter.CreateFolder(_cacheDir);
    }

    public RegistryVersion GetVersion(string name, string version)
    {
        RequireValidName(name);
        if (!SemVersion.TryParse(version, allowPartial: false, out _))
        {
            throw new BuildConfigurationException($"{name}: {FileNames.Display(version)} is not a semantic version.");
        }
        JsonElement? entry = FindVersion(LoadMetadata(name, refresh: false), version);
        if (entry is null)
        {
            // The cached metadata may predate the version. Ask the registry once more.
            entry = FindVersion(LoadMetadata(name, refresh: true), version);
        }
        if (entry is null)
        {
            throw new BuildConfigurationException($"The Unity registry has no {name} {version}.");
        }
        string source = $"{RegistryUrl}/{name} versions.{version}";
        JsonElement value = entry.Value;
        JsonElement dist = value.TryGetProperty("dist", out JsonElement d) ? d : throw new BuildConfigurationException($"{source} has no 'dist'.");
        return new RegistryVersion(
            name,
            version,
            JsonFiles.GetStringMap(value, "dependencies", source),
            JsonFiles.RequireString(dist, "tarball", source),
            JsonFiles.RequireString(dist, "shasum", source).ToLowerInvariant());
    }

    /// <summary>Uses the tarball that the Editor bundles when it has one. Otherwise downloads it once into the cache.</summary>
    public VerifiedTarball GetTarball(RegistryVersion version)
    {
        // GetVersion checked the name and the version, so the file name holds no separator and no "..".
        string fileName = $"{version.Name}-{version.Version}{TarballExtension}";
        string bundled = Path.Combine(_bundledDir, fileName);
        string? bundledSha1 = TrySha1(bundled);
        if (bundledSha1 is not null)
        {
            if (bundledSha1 != version.Sha1)
            {
                throw new BuildConfigurationException($"SHA-1 mismatch for the bundled tarball {bundled}. Registry: {version.Sha1}. File: {bundledSha1}.");
            }
            return new VerifiedTarball(bundled, bundledSha1, $"bundled with the Editor: {bundled}");
        }

        OutputPath cached = _cacheDir.Resolve(fileName);
        string? cachedSha1 = TrySha1(cached.FullPath);
        if (cachedSha1 is null)
        {
            Download(version.TarballUrl, cached);
            cachedSha1 = Hashing.Sha1OfFile(cached.FullPath);
        }
        if (cachedSha1 != version.Sha1)
        {
            _fileSystem.DeleteFile(cached);
            throw new BuildConfigurationException($"SHA-1 mismatch for {version.TarballUrl}. Registry: {version.Sha1}. Download: {cachedSha1}. The tool deleted the download. Run it again.");
        }
        return new VerifiedTarball(cached.FullPath, cachedSha1, $"downloaded from {version.TarballUrl}");
    }

    public void Dispose()
    {
        foreach (JsonDocument document in _metadata.Values)
        {
            document.Dispose();
        }
        _http.Dispose();
    }

    private static void RequireValidName(string name)
    {
        if (!PackageName.IsValid(name))
        {
            throw new BuildConfigurationException($"{FileNames.Display(name)} is not a valid package name.");
        }
    }

    private static JsonElement? FindVersion(JsonDocument metadata, string version)
    {
        if (metadata.RootElement.TryGetProperty("versions", out JsonElement versions)
            && versions.ValueKind == JsonValueKind.Object
            && versions.TryGetProperty(version, out JsonElement entry))
        {
            return entry;
        }
        return null;
    }

    private static string? TrySha1(string path)
    {
        try
        {
            return Hashing.Sha1OfFile(path);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private JsonDocument LoadMetadata(string name, bool refresh)
    {
        if (!refresh && _metadata.TryGetValue(name, out JsonDocument? loaded))
        {
            return loaded;
        }
        OutputPath cachePath = _cacheDir.Resolve(name + ".json");
        JsonDocument? document = refresh ? null : JsonFiles.TryRead(cachePath.FullPath);
        if (document is null)
        {
            string text = GetText($"{RegistryUrl}/{name}");
            document = JsonFiles.Parse(text, $"{RegistryUrl}/{name}");
            FileWriter.WriteTextAtomic(cachePath, text, _fileSystem);
        }
        if (_metadata.TryGetValue(name, out JsonDocument? previous))
        {
            previous.Dispose();
        }
        _metadata[name] = document;
        return document;
    }

    private string GetText(string url)
    {
        try
        {
            using HttpResponseMessage response = _http.GetAsync(url).GetAwaiter().GetResult();
            response.EnsureSuccessStatusCode();
            return response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw new BuildConfigurationException($"Could not read {url}: {e.Message}", e);
        }
    }

    private void Download(string url, OutputPath destination)
    {
        if (!url.StartsWith("https://", StringComparison.Ordinal))
        {
            throw new BuildConfigurationException($"Refusing to download {url}: the registry must use HTTPS.");
        }
        OutputPath partial = destination.WithSuffix(".partial");
        try
        {
            using HttpResponseMessage response = _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
            response.EnsureSuccessStatusCode();
            using (Stream source = response.Content.ReadAsStream())
            {
                FileWriter.WriteStream(partial, source);
            }
            _fileSystem.ReplaceFile(partial, destination);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw new BuildConfigurationException($"Could not download {url}: {e.Message}", e);
        }
    }
}

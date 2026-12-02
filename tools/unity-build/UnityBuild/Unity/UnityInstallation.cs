using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using UnityBuild.Infrastructure;
using UnityBuild.Versioning;

namespace UnityBuild.Unity;

/// <summary>The paths that the build uses inside one Unity Editor install (the Editor\Data folder).</summary>
internal sealed class UnityInstallation
{
    /// <summary>Where Unity Hub installs Editors by default. The folder name is the Editor version.</summary>
    public const string DefaultHubEditorsRoot = @"C:\Program Files\Unity\Hub\Editor";

    private static readonly Regex ProjectVersionLine = new(@"^m_EditorVersion:[ \t]*(\S+)[ \t]*\r?$", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    private UnityInstallation(string editorDataDir, UnityVersion version)
    {
        EditorDataDir = editorDataDir;
        Version = version;
    }

    public string EditorDataDir { get; }

    public UnityVersion Version { get; }

    public string DotnetHost => Path.Combine(EditorDataDir, "NetCoreRuntime", "dotnet.exe");

    public string CscDll => Path.Combine(EditorDataDir, "DotNetSdkRoslyn", "csc.dll");

    public string BundledPackagesDir => Path.Combine(EditorDataDir, "Resources", "PackageManager", "Editor");

    public string EditorManifestPath => Path.Combine(BundledPackagesDir, "manifest.json");

    public string BuiltInPackagesDir => Path.Combine(EditorDataDir, "Resources", "PackageManager", "BuiltInPackages");

    public string CompilationPipelineCommonDll => Path.Combine(EditorDataDir, "Managed", "Unity.CompilationPipeline.Common.dll");

    public string NetStandardDir => Path.Combine(EditorDataDir, "NetStandard");

    public string NetFramework48ReferenceDir => Path.Combine(EditorDataDir, "UnityReferenceAssemblies", "unity-4.8-api");

    /// <summary>Opens the install and reads its version from Unity.exe, one folder above Editor\Data.</summary>
    public static UnityInstallation Open(string editorDataDir)
    {
        string fullDataDir = Path.GetFullPath(editorDataDir);
        string unityExe = Path.Combine(fullDataDir, "..", "Unity.exe");
        FileVersionInfo info;
        try
        {
            info = FileVersionInfo.GetVersionInfo(Path.GetFullPath(unityExe));
        }
        catch (FileNotFoundException e)
        {
            throw new BuildConfigurationException($"No Unity Editor at {fullDataDir}: {Path.GetFullPath(unityExe)} does not exist.", e);
        }
        string productVersion = info.ProductVersion ?? string.Empty;
        // Unity.exe reports "6000.3.25f1_<changeset>".
        string versionText = productVersion.Split('_')[0];
        UnityVersion version = UnityVersion.Parse(versionText, $"{unityExe} product version");
        var installation = new UnityInstallation(fullDataDir, version);
        installation.RequireFile(installation.DotnetHost);
        installation.RequireFile(installation.CscDll);
        installation.RequireFile(installation.EditorManifestPath);
        return installation;
    }

    /// <summary>Reads m_EditorVersion from ProjectSettings\ProjectVersion.txt.</summary>
    public static UnityVersion ReadProjectVersion(string projectRoot)
    {
        string path = Path.Combine(projectRoot, "ProjectSettings", "ProjectVersion.txt");
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new BuildConfigurationException($"{path} does not exist. Every Unity project has it.", e);
        }
        Match match = ProjectVersionLine.Match(text);
        if (!match.Success)
        {
            throw new BuildConfigurationException($"{path} has no m_EditorVersion line.");
        }
        return UnityVersion.Parse(match.Groups[1].Value, path);
    }

    public static string DefaultEditorDataDir(UnityVersion version)
    {
        return Path.Combine(DefaultHubEditorsRoot, version.ToString(), "Editor", "Data");
    }

    /// <summary>A folder inside Editor\Data, given relative to it with '/' or '\'. Throws when the path leaves Editor\Data.</summary>
    public string DataSubfolder(string relativePath)
    {
        string root = EditorDataDir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string full = Path.GetFullPath(Path.Combine(EditorDataDir, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (Path.IsPathRooted(relativePath) || !full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new BuildConfigurationException($"'{relativePath}' must be a folder inside {EditorDataDir}.");
        }
        return full;
    }

    private void RequireFile(string path)
    {
        try
        {
            using FileStream stream = File.OpenRead(path);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new BuildConfigurationException($"The Unity install at {EditorDataDir} is incomplete: {path} does not exist.", e);
        }
    }
}

using System;
using System.IO;
using System.Linq;

namespace UnityBuild.Infrastructure;

/// <summary>
/// The folder that receives one run's compiler output and reports. The tool cleans parts of it on every run,
/// so it uses only an empty folder or a folder that it made before (it holds the marker file).
/// </summary>
internal sealed class OutputFolder
{
    private const string MarkerName = ".unity-build-output";
    private const string MarkerText = "This folder holds output of tools/unity-build. The tool deletes and rewrites its contents.\n";
    private const string ReportFolderName = "report";
    private const string AssemblyResultsName = "assemblies.json";

    private readonly OutputRoot _root;
    private readonly RetryingFileSystem _fileSystem;

    private OutputFolder(OutputRoot root, RetryingFileSystem fileSystem)
    {
        _root = root;
        _fileSystem = fileSystem;
    }

    public OutputRoot ReportDir => _root.Subfolder(ReportFolderName);

    public static OutputFolder Claim(string root, RetryingFileSystem fileSystem)
    {
        OutputRoot outputRoot = OutputRoot.At(root);
        FileWriter.CreateFolder(outputRoot);
        OutputPath marker = outputRoot.Resolve(MarkerName);
        try
        {
            File.ReadAllText(marker.FullPath);
        }
        catch (FileNotFoundException)
        {
            if (Directory.EnumerateFileSystemEntries(outputRoot.FullPath).Any())
            {
                throw new BuildConfigurationException($"The output folder {outputRoot.FullPath} is not empty, and tools/unity-build did not make it. Choose an empty or new folder.");
            }
            FileWriter.WriteText(marker, MarkerText);
        }
        return new OutputFolder(outputRoot, fileSystem);
    }

    /// <summary>Deletes what an earlier run wrote for this profile, so the folder holds only this run's output.</summary>
    public OutputRoot CleanProfileDir(string profileName)
    {
        if (string.Equals(profileName, ReportFolderName, StringComparison.OrdinalIgnoreCase))
        {
            throw new BuildConfigurationException($"A profile cannot be named '{ReportFolderName}'. The report uses that folder.");
        }
        OutputPath directory = _root.Resolve(profileName);
        _fileSystem.DeleteDirectoryIfPresent(directory);
        _fileSystem.CreateDirectory(directory);
        return OutputRoot.Folder(directory);
    }

    /// <summary>
    /// Deletes the assembly results of every profile folder. A build attempt does this before any step that can fail.
    /// So a result that a tool finds later comes from the latest attempt: a failed attempt, or one that builds only
    /// some profiles, leaves no older result behind.
    /// </summary>
    public void ForgetAssemblyResults()
    {
        foreach (string folder in Directory.EnumerateDirectories(_root.FullPath))
        {
            _fileSystem.DeleteFile(_root.Resolve(Path.GetFileName(folder), AssemblyResultsName));
        }
    }

    /// <summary>The assembly results of one profile, next to the profile's bin, rsp and log folders.</summary>
    public OutputPath AssemblyResultsOf(string profileName)
    {
        return _root.Resolve(profileName, AssemblyResultsName);
    }
}

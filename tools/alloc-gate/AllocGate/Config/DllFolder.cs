using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IlScan;

namespace AllocGate.Config;

/// <summary>The DLLs at the top level of a folder, and DLLs by assembly name: the file name without ".dll".</summary>
internal static class DllFolder
{
    private const string DllPattern = "*.dll";

    public static IReadOnlyList<string> List(string folder)
    {
        try
        {
            return Directory.EnumerateFiles(folder, DllPattern, SearchOption.TopDirectoryOnly).Order(StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ScanException($"Cannot list the folder {folder}: {ex.Message}");
        }
    }

    /// <summary>The first DLL of each assembly name, ignoring case.</summary>
    public static IReadOnlyDictionary<string, string> ByAssemblyName(IEnumerable<string> dlls) =>
        dlls.GroupBy(AssemblyName, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

    public static string AssemblyName(string dllPath) => Path.GetFileNameWithoutExtension(dllPath.AsSpan()).ToString();
}

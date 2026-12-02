using System;
using System.Collections.Generic;
using System.IO;
using UnityBuild.Infrastructure;

namespace UnityBuild.Unity;

/// <summary>
/// The .NET class library references for an API compatibility level. The sets follow UnityEditor.dll 6000.3.25f1,
/// MonoLibraryHelpers.GetSystemLibraryReferences and GetEditorExtensionsReferences.
/// </summary>
internal static class SystemReferences
{
    public const string NetStandard21 = "netstandard2.1";
    public const string NetFramework48 = "netframework4.8";

    public static readonly IReadOnlyCollection<string> Known = new[] { NetStandard21, NetFramework48 };

    // MonoLibraryHelpers.GetSystemReferences, GetNet46SystemReferences and GetMonoProfileNetstandardFacadeReferences, in that order.
    private static readonly string[] NetFrameworkLibraries =
    {
        "mscorlib.dll", "System.dll", "System.Core.dll", "System.Runtime.Serialization.dll", "System.Xml.dll", "System.Xml.Linq.dll",
        "System.Numerics.dll", "System.Numerics.Vectors.dll", "System.Net.Http.dll", "System.IO.Compression.dll", "Microsoft.CSharp.dll", "System.Data.dll",
        "System.Data.DataSetExtensions.dll", "System.Drawing.dll", "System.IO.Compression.FileSystem.dll", "System.ComponentModel.Composition.dll", "System.Transactions.dll",
    };

    private const string DllPattern = "*.dll";

    /// <summary>The references of one API level. Editor-only assemblies on .NET Standard also get NetStandard\EditorExtensions.</summary>
    public static IReadOnlyList<string> For(string apiLevel, bool editorOnlyAssembly, UnityInstallation unity)
    {
        return apiLevel switch
        {
            NetStandard21 => NetStandard(unity, editorOnlyAssembly),
            NetFramework48 => NetFramework(unity),
            _ => throw new BuildConfigurationException($"Unknown API level '{apiLevel}'."),
        };
    }

    private static List<string> NetStandard(UnityInstallation unity, bool editorOnlyAssembly)
    {
        string root = unity.NetStandardDir;
        var references = new List<string> { Path.Combine(root, "ref", "2.1.0", "netstandard.dll") };
        references.AddRange(Files(Path.Combine(root, "compat", "2.1.0", "shims", "netstandard")));
        references.AddRange(Files(Path.Combine(root, "Extensions", "2.0.0")));
        references.AddRange(Files(Path.Combine(root, "compat", "2.1.0", "shims", "netfx")));
        if (editorOnlyAssembly)
        {
            references.AddRange(Files(Path.Combine(root, "EditorExtensions")));
        }
        return references;
    }

    private static List<string> NetFramework(UnityInstallation unity)
    {
        string apiDir = unity.NetFramework48ReferenceDir;
        string facadesDir = Path.Combine(apiDir, "Facades");
        var references = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string library in NetFrameworkLibraries)
        {
            foreach (string directory in new[] { apiDir, facadesDir })
            {
                string path = Path.Combine(directory, library);
                if (IsFile(path))
                {
                    if (seen.Add(path))
                    {
                        references.Add(path);
                    }
                    break;
                }
            }
        }
        foreach (string facade in Files(facadesDir))
        {
            if (seen.Add(facade))
            {
                references.Add(facade);
            }
        }
        return references;
    }

    private static bool IsFile(string path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.Directory) == 0;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    private static string[] Files(string directory)
    {
        try
        {
            string[] files = Directory.GetFiles(directory, DllPattern);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            return files;
        }
        catch (DirectoryNotFoundException e)
        {
            throw new BuildConfigurationException($"The Unity install has no reference folder {directory}.", e);
        }
    }
}

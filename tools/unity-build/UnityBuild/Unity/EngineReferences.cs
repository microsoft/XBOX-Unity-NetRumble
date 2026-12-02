using System;
using System.Collections.Generic;
using System.IO;
using UnityBuild.Infrastructure;
using UnityBuild.Packages;

namespace UnityBuild.Unity;

/// <summary>
/// The UnityEngine and UnityEditor reference assemblies of a profile. Players compile against the engine assemblies of
/// the player variation (for IL2CPP: PlaybackEngines\windowsstandalonesupport\Variations\il2cpp\Managed; Editor\Unity.dll
/// names "Variations/il2cpp"). Their API differs from the Editor's: for example NativeArray&lt;T&gt;.ReadOnly has no
/// AtomicSafetyHandle constructor. The Editor compiles against Editor\Data\Managed\UnityEngine, which also holds the UnityEditor assemblies.
/// A module assembly such as UnityEngine.Physics2DModule.dll belongs to the built-in package com.unity.modules.physics2d,
/// and the build references it only when that package is resolved (Unity Manual, "Built-in packages"; the module-to-package
/// naming of UnityEditor.Build.Reporting.StrippingInfo).
/// </summary>
internal sealed class EngineReferences
{
    private const string EnginePrefix = "UnityEngine.";
    private const string EditorPrefix = "UnityEditor.";
    private const string ModuleSuffix = "Module.dll";
    private const string EngineFacade = "UnityEngine.dll";
    private const string EditorFacade = "UnityEditor.dll";

    private readonly HashSet<string> _moduleKeys;

    public EngineReferences(BuiltInPackageIndex builtIns)
    {
        _moduleKeys = new HashSet<string>(builtIns.ModuleKeys(), StringComparer.Ordinal);
    }

    public IReadOnlyList<string> For(string engineAssemblyDir, bool editor, IReadOnlySet<string> resolvedPackageNames)
    {
        var references = new List<string> { Path.Combine(engineAssemblyDir, EngineFacade) };
        if (editor)
        {
            references.Add(Path.Combine(engineAssemblyDir, EditorFacade));
        }
        string[] files;
        try
        {
            files = Directory.GetFiles(engineAssemblyDir, "*" + ModuleSuffix);
        }
        catch (DirectoryNotFoundException e)
        {
            throw new BuildConfigurationException($"The Unity install has no engine assembly folder {engineAssemblyDir}.", e);
        }
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        foreach (string file in files)
        {
            string name = Path.GetFileName(file);
            string? prefix = name.StartsWith(EnginePrefix, StringComparison.Ordinal) ? EnginePrefix
                : editor && name.StartsWith(EditorPrefix, StringComparison.Ordinal) ? EditorPrefix
                : null;
            if (prefix is null)
            {
                continue;
            }
            string moduleKey = name[prefix.Length..^ModuleSuffix.Length].ToLowerInvariant();
            if (!_moduleKeys.Contains(moduleKey) || resolvedPackageNames.Contains(BuiltInPackageIndex.ModulePackageName(moduleKey)))
            {
                references.Add(file);
            }
        }
        return references;
    }
}

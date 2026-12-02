using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;
using UnityBuild.Infrastructure;

namespace UnityBuild.Assemblies;

internal sealed record VersionDefineData(string Name, string Expression, string Define);

/// <summary>
/// An assembly definition (.asmdef) as Unity reads it (Unity Manual, "Assembly Definition file format reference").
/// The legacy "optionalUnityReferences": ["TestAssemblies"] turns into the test settings that
/// UnityEditor.Scripting.ScriptCompilation.CustomScriptAssemblyData applies: not auto referenced, override references,
/// the TestRunner references, nunit.framework.dll and the UNITY_INCLUDE_TESTS constraint.
/// </summary>
internal sealed class AsmdefData
{
    public const string EditorPlatform = "Editor";
    public const string IncludeTestsDefine = "UNITY_INCLUDE_TESTS";
    public const string TestsFrameworkDefine = "UNITY_TESTS_FRAMEWORK";
    public const string GuidReferencePrefix = "GUID:";

    private static readonly string[] LegacyTestReferences = { "UnityEngine.TestRunner", "UnityEditor.TestRunner" };
    private const string LegacyTestPrecompiledReference = "nunit.framework.dll";
    private static readonly Regex DefineSymbol = new(@"^[A-Za-z_][A-Za-z0-9_]*\z", RegexOptions.CultureInvariant);

    private readonly List<string> _references = new();
    private readonly List<string> _includePlatforms = new();
    private readonly List<string> _excludePlatforms = new();
    private readonly List<string> _precompiledReferences = new();
    private readonly List<string> _defineConstraints = new();
    private readonly List<VersionDefineData> _versionDefines = new();

    private AsmdefData()
    {
    }

    public string Name { get; private set; } = string.Empty;

    public IReadOnlyList<string> References => _references;

    public IReadOnlyList<string> IncludePlatforms => _includePlatforms;

    public IReadOnlyList<string> ExcludePlatforms => _excludePlatforms;

    public bool AllowUnsafeCode { get; private set; }

    public bool OverrideReferences { get; private set; }

    public IReadOnlyList<string> PrecompiledReferences => _precompiledReferences;

    public bool AutoReferenced { get; private set; } = true;

    public IReadOnlyList<string> DefineConstraints => _defineConstraints;

    public IReadOnlyList<VersionDefineData> VersionDefines => _versionDefines;

    public bool NoEngineReferences { get; private set; }

    public bool IsEditorOnly => IncludePlatforms.Count == 1 && string.Equals(IncludePlatforms[0], EditorPlatform, StringComparison.Ordinal);

    public static AsmdefData Read(string path)
    {
        using JsonDocument document = JsonFiles.Read(path);
        JsonElement root = JsonFiles.RequireObject(document.RootElement, path);
        var data = new AsmdefData
        {
            Name = RequireFileName(JsonFiles.RequireString(root, "name", path), path),
            AllowUnsafeCode = JsonFiles.GetBool(root, "allowUnsafeCode", false, path),
            OverrideReferences = JsonFiles.GetBool(root, "overrideReferences", false, path),
            AutoReferenced = JsonFiles.GetBool(root, "autoReferenced", true, path),
            NoEngineReferences = JsonFiles.GetBool(root, "noEngineReferences", false, path),
        };
        data._references.AddRange(JsonFiles.GetStringArray(root, "references", path));
        data._includePlatforms.AddRange(JsonFiles.GetStringArray(root, "includePlatforms", path));
        data._excludePlatforms.AddRange(JsonFiles.GetStringArray(root, "excludePlatforms", path));
        data._precompiledReferences.AddRange(JsonFiles.GetStringArray(root, "precompiledReferences", path));
        data._defineConstraints.AddRange(JsonFiles.GetStringArray(root, "defineConstraints", path));
        if (root.TryGetProperty("versionDefines", out JsonElement versionDefines) && versionDefines.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in versionDefines.EnumerateArray())
            {
                string source = $"{path} versionDefines";
                JsonFiles.RequireObject(item, source);
                data._versionDefines.Add(new VersionDefineData(
                    JsonFiles.GetString(item, "name", source) ?? string.Empty,
                    JsonFiles.GetString(item, "expression", source) ?? string.Empty,
                    RequireSymbolOrEmpty(JsonFiles.GetString(item, "define", source) ?? string.Empty, path)));
            }
        }
        if (JsonFiles.GetStringArray(root, "optionalUnityReferences", path).Count > 0)
        {
            data.ApplyLegacyTestSettings();
        }
        return data;
    }

    /// <summary>A C# conditional compilation symbol. Define constraints and version defines use these symbols.</summary>
    public static bool IsDefineSymbol(string text)
    {
        return DefineSymbol.IsMatch(text);
    }

    // The name becomes the file names <name>.dll, .pdb, .rsp and .log in the output folder.
    private static string RequireFileName(string name, string path)
    {
        return FileNames.Problem(name) is string problem
            ? throw new BuildConfigurationException($"{path}: the assembly name {FileNames.Display(name)} cannot be a file name: {problem}. The build writes <name>.dll, .pdb, .rsp and .log files.")
            : name;
    }

    // The build passes each version define to the compiler as -define:<symbol>. Any other text could add compiler options.
    private static string RequireSymbolOrEmpty(string define, string path)
    {
        return define.Length == 0 || IsDefineSymbol(define)
            ? define
            : throw new BuildConfigurationException($"{path}: the version define {FileNames.Display(define)} is not a C# symbol. The compiler gets it on its command line, so it must be one.");
    }

    private void ApplyLegacyTestSettings()
    {
        AutoReferenced = false;
        OverrideReferences = true;
        foreach (string reference in LegacyTestReferences)
        {
            AddOnce(_references, reference);
        }
        AddOnce(_precompiledReferences, LegacyTestPrecompiledReference);
        AddOnce(_defineConstraints, IncludeTestsDefine);
    }

    private static void AddOnce(List<string> list, string value)
    {
        if (!list.Contains(value))
        {
            list.Add(value);
        }
    }
}

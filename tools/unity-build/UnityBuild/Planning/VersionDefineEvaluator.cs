using System;
using System.Collections.Generic;
using UnityBuild.Assemblies;
using UnityBuild.Versioning;

namespace UnityBuild.Planning;

internal sealed record VersionDefineResult(IReadOnlyList<string> Defines, IReadOnlyList<string> Warnings);

/// <summary>
/// Evaluates asmdef "versionDefines" the way UnityEditor.dll 6000.3.25f1 does (EditorCompilation.GetTargetAssemblyDefines):
/// a define applies when its resource is present and its expression contains the resource's version.
/// The resource "Unity" is the Editor version. Any other resource is a resolved package, built-in modules included.
/// An empty expression means "the resource is present". An invalid expression defines nothing and gives a warning.
/// </summary>
internal sealed class VersionDefineEvaluator
{
    public const string UnityResource = "Unity";

    private readonly UnityVersion _unity;
    private readonly IReadOnlyDictionary<string, string> _packageVersions;

    public VersionDefineEvaluator(UnityVersion unity, IReadOnlyDictionary<string, string> packageVersions)
    {
        _unity = unity;
        _packageVersions = packageVersions;
    }

    public VersionDefineResult Evaluate(AssemblyDefinition assembly)
    {
        var defines = new List<string>();
        var warnings = new List<string>();
        foreach (VersionDefineData versionDefine in assembly.Data.VersionDefines)
        {
            if (versionDefine.Define.Length == 0)
            {
                continue;
            }
            bool applies;
            if (versionDefine.Name == UnityResource)
            {
                applies = Applies(versionDefine, _unity, UnityVersion.TryParse, warnings);
            }
            else if (_packageVersions.TryGetValue(versionDefine.Name, out string? version))
            {
                if (!SemVersion.TryParse(version, allowPartial: false, out SemVersion packageVersion))
                {
                    warnings.Add($"versionDefines: package {versionDefine.Name} has version '{version}', which is not a semantic version.");
                    continue;
                }
                applies = Applies(versionDefine, packageVersion, ParsePartialSemVersion, warnings);
            }
            else
            {
                continue;
            }
            if (applies && !defines.Contains(versionDefine.Define))
            {
                defines.Add(versionDefine.Define);
            }
        }
        return new VersionDefineResult(defines, warnings);
    }

    private static bool ParsePartialSemVersion(string text, out SemVersion version)
    {
        return SemVersion.TryParse(text, allowPartial: true, out version);
    }

    private static bool Applies<T>(VersionDefineData versionDefine, T version, VersionRange<T>.VersionParser parse, List<string> warnings)
        where T : IComparable<T>
    {
        if (versionDefine.Expression.Length == 0)
        {
            return true;
        }
        VersionRange<T>? range = VersionRange<T>.TryParse(versionDefine.Expression, parse);
        if (range is null)
        {
            warnings.Add($"versionDefines: the expression '{versionDefine.Expression}' for {versionDefine.Name} is invalid, so {versionDefine.Define} is not defined.");
            return false;
        }
        return range.Contains(version);
    }
}

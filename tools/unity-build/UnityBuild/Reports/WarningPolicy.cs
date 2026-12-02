// Which compiler warnings fail a profile, and how a failure reason names a warning of the warning rule.
using System;
using System.IO;
using UnityBuild.Compilation;
using UnityBuild.Profiles;

namespace UnityBuild.Reports;

/// <summary>
/// Which compiler warnings fail a profile: those of the PlayFab adapter's assemblies and those of the warning rule's assemblies.
/// It also names a warning of the warning rule for the failure reasons, with its file relative to the project root, so
/// a failure line holds no path of the computer that ran the build.
/// </summary>
internal sealed class WarningPolicy
{
    private readonly string _projectRoot;

    public WarningPolicy(KitAssemblies kit, WarningRule rule, string projectRoot)
    {
        Kit = kit;
        Rule = rule;
        _projectRoot = Path.GetFullPath(projectRoot);
    }

    public KitAssemblies Kit { get; }

    public WarningRule Rule { get; }

    public bool IsKit(string assemblyName)
    {
        return Kit.Contains(assemblyName);
    }

    /// <summary>True for an assembly of the warning rule that is not the PlayFab adapter's. The PlayFab adapter has its own rule.</summary>
    public bool IsRuleAssembly(string assemblyName)
    {
        return !Kit.Contains(assemblyName) && Rule.Contains(assemblyName);
    }

    /// <summary>A warning as "assembly: file(line,column): ID: message", with the file relative to the project root.</summary>
    public string Name(string assemblyName, CompilerDiagnostic warning)
    {
        if (warning.File is null)
        {
            return $"{assemblyName}: {warning.Id}: {warning.Message}";
        }
        string file = Path.GetFullPath(warning.File);
        string relative = Path.GetRelativePath(_projectRoot, file);
        bool outside = relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relative);
        string shown = (outside ? Path.GetFileName(file) : relative).Replace('\\', '/');
        return $"{assemblyName}: {shown}({warning.Line},{warning.Column}): {warning.Id}: {warning.Message}";
    }
}

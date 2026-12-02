using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using UnityBuild.Infrastructure;
using UnityBuild.Packages;

namespace UnityBuild.Reports;

/// <summary>Writes the report as build-report.json (every detail) and build-report.md (a readable summary), and the assembly results of each profile.</summary>
internal static class ReportWriter
{
    public const string JsonFileName = "build-report.json";
    public const string MarkdownFileName = "build-report.md";

    // The Markdown report lists this many warnings per list. The JSON report lists all of them.
    private const int MarkdownWarningLimit = 40;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static (string Json, string Markdown) Write(BuildReport report, OutputRoot reportDir, RetryingFileSystem fileSystem)
    {
        OutputPath json = reportDir.Resolve(JsonFileName);
        OutputPath markdown = reportDir.Resolve(MarkdownFileName);
        FileWriter.WriteTextAtomic(json, JsonSerializer.Serialize(report, JsonOptions).ReplaceLineEndings("\n") + "\n", fileSystem);
        FileWriter.WriteTextAtomic(markdown, Markdown(report), fileSystem);
        return (json.FullPath, markdown.FullPath);
    }

    /// <summary>Writes a profile's assembly results to the file that <see cref="OutputFolder.AssemblyResultsOf"/> names.</summary>
    public static void WriteAssemblyResults(ProfileAssemblyResults results, OutputPath file, RetryingFileSystem fileSystem)
    {
        FileWriter.WriteTextAtomic(file, JsonSerializer.Serialize(results, JsonOptions).ReplaceLineEndings("\n") + "\n", fileSystem);
    }

    private static string Markdown(BuildReport report)
    {
        var md = new MarkdownText();
        md.Line("# Editorless build report");
        md.Blank();
        md.Line("This report comes from tools/unity-build. It is a static check, not a Unity build.");
        md.Line("It runs no IL post-processors, no source generators and no IL2CPP. The define sets come from profiles.json, and the line Defines gives their status.");
        md.Blank();
        md.Bullet($"Result: **{report.Result}** (exit code {report.ExitCode})");
        md.Bullet($"Generated (UTC): {report.GeneratedAtUtc}");
        md.Bullet($"Project: `{report.ProjectRoot}`");
        if (report.UnityVersion is not null)
        {
            md.Bullet($"Unity: {report.UnityVersion} (`{report.UnityEditorDataDir}`)");
        }
        if (report.Compiler is not null)
        {
            md.Bullet($"Compiler: {report.Compiler}");
        }
        md.Bullet($"Defines: {report.DefineStatus}");
        if (report.Error is not null)
        {
            md.Blank();
            md.Line("## Configuration or environment error");
            md.Blank();
            md.Line(MarkdownText.Escape(report.Error));
            return md.ToString();
        }
        if (report.DefineNote is not null)
        {
            md.Blank();
            md.Line(MarkdownText.Escape(report.DefineNote));
        }

        ProfileSummary(md, report);
        Analyzers(md, report);
        Packages(md, report);
        ProjectNotes(md, report);
        DefineSources(md, report);
        foreach (ReportProfile profile in report.Profiles)
        {
            ProfileDetails(md, profile);
        }
        return md.ToString();
    }

    private static void Analyzers(MarkdownText md, BuildReport report)
    {
        md.Blank();
        md.Line("## Analyzers");
        md.Blank();
        md.Line($"The PlayFab adapter assemblies are the ones whose names start with `{report.PlayFabAdapterAssemblyPrefix}`. A warning in one of them fails the profile.");
        md.Line("They also compile with `-doc`. So a public type or member without XML documentation gives a warning, and so does malformed XML documentation.");
        if (report.WarningRuleAssemblyPrefixes.Count > 0)
        {
            md.Line($"The warning rule names the assemblies whose names start with {string.Join(" or ", report.WarningRuleAssemblyPrefixes.Select(prefix => $"`{prefix}`"))}. A warning in one of them fails the profile too. They compile without the analyzers and without `-doc`.");
        }
        if (report.Analyzers.Count == 0)
        {
            md.Line("No analyzers ran. `tools/build.ps1` passes Microsoft.Unity.Analyzers to the build.");
            return;
        }
        md.Line("Every PlayFab adapter assembly compiles with these files, and no other assembly does. The Assemblies table of each profile shows the compiler options.");
        md.Blank();
        md.Row("Kind", "File", "SHA-256");
        md.Row("---", "---", "---");
        foreach (ReportAnalyzerFile file in report.Analyzers)
        {
            md.Row(file.Kind, file.Path, file.Sha256);
        }
    }

    private static void ProfileSummary(MarkdownText md, BuildReport report)
    {
        md.Blank();
        md.Line("## Profiles");
        md.Blank();
        md.Row("Profile", "Result", "Compiled", "Skipped", "Failed", "Not built", "Blocked", "The PlayFab adapter warnings", "Warning-rule warnings", "Third-party warnings");
        md.Row("---", "---", "---", "---", "---", "---", "---", "---", "---", "---");
        foreach (ReportProfile p in report.Profiles)
        {
            md.Row(p.Name, p.Passed ? "pass" : "fail", Count(p.Counts.Compiled), Count(p.Counts.Skipped), Count(p.Counts.Failed), Count(p.Counts.NotBuilt), Count(p.Counts.Blocked), Count(p.PlayFabAdapterWarnings.Count), Count(p.WarningRuleWarnings.Count), Count(p.ThirdPartyWarnings.Count));
        }
    }

    private static void Packages(MarkdownText md, BuildReport report)
    {
        md.Blank();
        md.Line("## Resolved packages");
        md.Blank();
        md.Row("Package", "Version", "Source", "Direct", "Hash");
        md.Row("---", "---", "---", "---", "---");
        foreach (ReportPackage p in report.Packages)
        {
            md.Row(p.Name, p.Version, p.Source, p.Direct ? "yes" : "no", p.HashKind == PackageStore.NoHash ? PackageStore.NoHash : $"{p.HashKind}: {p.Hash}");
        }
        GitPackages(md, report);
        if (report.ResolutionNotes.Count > 0)
        {
            md.Blank();
            md.Line("### Resolution notes");
            md.Blank();
            foreach (string note in report.ResolutionNotes)
            {
                md.Bullet(MarkdownText.Escape(note));
            }
        }
    }

    // The URL has no user information. The path counts from the repository root.
    private static void GitPackages(MarkdownText md, BuildReport report)
    {
        List<ReportPackage> packages = report.Packages.Where(p => p.Git is not null).ToList();
        if (packages.Count == 0)
        {
            return;
        }
        md.Blank();
        md.Line("### Git packages");
        md.Blank();
        md.Row("Package", "Repository URL", "Path", "Requested revision", "Resolved commit");
        md.Row("---", "---", "---", "---", "---");
        foreach (ReportPackage p in packages)
        {
            ReportGitSource git = p.Git!;
            md.Row(p.Name, git.Url, git.Path, git.Revision ?? "none (the default branch)", git.Commit);
        }
    }

    private static void ProjectNotes(MarkdownText md, BuildReport report)
    {
        if (report.CatalogProblems.Count == 0 && report.CatalogNotes.Count == 0)
        {
            return;
        }
        md.Blank();
        md.Line("## Project setup");
        if (report.CatalogProblems.Count > 0)
        {
            md.Blank();
            md.Line("Problems (each one fails every profile):");
            md.Blank();
            foreach (string problem in report.CatalogProblems)
            {
                md.Bullet(MarkdownText.Escape(problem));
            }
        }
        if (report.CatalogNotes.Count > 0)
        {
            md.Blank();
            md.Line("Notes:");
            md.Blank();
            foreach (string note in report.CatalogNotes)
            {
                md.Bullet(MarkdownText.Escape(note));
            }
        }
    }

    private static void DefineSources(MarkdownText md, BuildReport report)
    {
        md.Blank();
        md.Line("## Define groups and their sources");
        md.Blank();
        md.Row("Group", "Source");
        md.Row("---", "---");
        foreach (ReportDefineGroup group in report.DefineGroups)
        {
            md.Row(group.Group, group.Source);
        }
    }

    private static void ProfileDetails(MarkdownText md, ReportProfile profile)
    {
        md.Blank();
        md.Line($"## Profile {profile.Name}");
        md.Blank();
        md.Line(MarkdownText.Escape(profile.Description));
        md.Blank();
        md.Bullet($"Target: {profile.Target}. Platform: {profile.Platform}. Optimize: {(profile.Optimize ? "yes" : "no")}.");
        md.Bullet($"Result: **{(profile.Passed ? "pass" : "fail")}**");
        foreach (string reason in profile.FailureReasons)
        {
            md.Bullet(MarkdownText.Escape(reason));
        }
        foreach (string problem in profile.Problems)
        {
            md.Bullet("Problem: " + MarkdownText.Escape(problem));
        }

        foreach (ReportDefineSet set in profile.DefineSets)
        {
            md.Blank();
            md.Line($"### Defines for API level {set.ApiLevel}");
            md.Blank();
            md.Line(string.Join(", ", set.Defines.Select(d => $"`{d.Name}` ({d.Group})")));
        }

        md.Blank();
        md.Line("### Assemblies");
        md.Blank();
        md.Row("Assembly", "Package", "Result", "Details");
        md.Row("---", "---", "---", "---");
        foreach (ReportAssembly assembly in profile.Assemblies)
        {
            md.Row(assembly.Name, assembly.Package, assembly.Status, Details(assembly));
        }

        WarningList(md, "The PlayFab adapter warnings (each one fails the profile)", profile.PlayFabAdapterWarnings);
        WarningList(md, "Warning-rule warnings (each one fails the profile)", profile.WarningRuleWarnings);
        WarningList(md, "Third-party warnings", profile.ThirdPartyWarnings);
    }

    private static string Details(ReportAssembly assembly)
    {
        var parts = new List<string>();
        if (assembly.Reason is not null)
        {
            parts.Add(assembly.Reason);
        }
        if (assembly.Status is ReportBuilder.StatusCompiled or ReportBuilder.StatusFailed)
        {
            parts.Add($"{assembly.Errors.Count} error(s), {assembly.Warnings.Count} warning(s){(assembly.WarningsSuppressed ? " (immutable package: -warn:0)" : string.Empty)}.");
        }
        if (assembly.Errors.Count > 0)
        {
            parts.Add($"First error: {assembly.Errors[0]}");
        }
        if (assembly.VersionDefines.Count > 0)
        {
            parts.Add($"Version defines: {string.Join(", ", assembly.VersionDefines)}.");
        }
        if (assembly.AnalyzerOptions.Count > 0)
        {
            parts.Add($"Analyzer options: {string.Join(" ", assembly.AnalyzerOptions)}");
        }
        if (assembly.IgnoredReferences.Count > 0)
        {
            parts.Add($"Ignored references: {string.Join("; ", assembly.IgnoredReferences)}");
        }
        return string.Join(" ", parts);
    }

    private static void WarningList(MarkdownText md, string title, IReadOnlyList<string> warnings)
    {
        md.Blank();
        md.Line($"### {title}: {warnings.Count}");
        if (warnings.Count == 0)
        {
            return;
        }
        md.Blank();
        foreach (string warning in warnings.Take(MarkdownWarningLimit))
        {
            md.Bullet(MarkdownText.Escape(warning));
        }
        if (warnings.Count > MarkdownWarningLimit)
        {
            md.Blank();
            md.Line($"The list stops at {MarkdownWarningLimit}. {JsonFileName} has all {warnings.Count}.");
        }
    }

    private static string Count(int value)
    {
        return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed class MarkdownText
    {
        private readonly StringBuilder _text = new();

        public static string Escape(string text)
        {
            return text.Replace("\r", string.Empty, StringComparison.Ordinal)
                .Replace("\n", " ", StringComparison.Ordinal)
                .Replace("|", "\\|", StringComparison.Ordinal)
                .Replace("<", "&lt;", StringComparison.Ordinal)
                .Replace(">", "&gt;", StringComparison.Ordinal);
        }

        public void Line(string text)
        {
            _text.Append(text).Append('\n');
        }

        public void Blank()
        {
            _text.Append('\n');
        }

        public void Bullet(string text)
        {
            _text.Append("- ").Append(text).Append('\n');
        }

        public void Row(params string[] cells)
        {
            _text.Append("| ").Append(string.Join(" | ", cells.Select(Escape))).Append(" |\n");
        }

        public override string ToString()
        {
            return _text.ToString();
        }
    }
}

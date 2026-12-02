// The package file check: each file of a package's layout must be on the allow list, and no file may break a deny rule.
using System;
using System.Collections.Generic;
using System.IO;

namespace ReleaseCheck;

/// <summary>
/// The package file check. It reads the files of a package's layout, as the package tool lists them, and fails each file
/// that breaks a deny rule, and each file that no allow rule names.
/// </summary>
/// <remarks>
/// The deny rules come before the allow list: a file that breaks a deny rule fails, also when an allow rule names it. An
/// allow rule that matches no file is a note, not a problem, because some files come only with some settings. Each kind of
/// release player has its own allow list (<see cref="IPlayerProfile"/>), and the deny rules are the same for each.
/// </remarks>
internal sealed class PackageFileCheck : ICheck
{
    private const string ListOption = "--list";

    public string Command => "files";

    public string Usage => $"{ListOption} <content-files.txt> {PlayerProfiles.Usage}: the files of a package's layout, one path in the package on each line.";

    public CheckReport Run(CommandLine commandLine, ReleaseRules rules)
    {
        IPlayerProfile profile = PlayerProfiles.FromCommandLine(commandLine, rules);
        string[] paths = ReadList(commandLine.Required(ListOption));
        var problems = new List<string>();
        var used = new HashSet<PathRule>();

        foreach (string path in paths)
        {
            foreach (PathRule rule in rules.DeniedFiles)
            {
                if (rule.Pattern.Matches(path))
                {
                    problems.Add($"{path} breaks the deny rule {rule.Pattern.Text}: {rule.Why}");
                }
            }

            PathRule? allowed = FirstMatch(profile.AllowedFiles, path);
            if (allowed is null)
            {
                problems.Add($"{path} is on no allow rule. Keep the file out of the player, or add an allow rule with its reason after a review.");
            }
            else
            {
                used.Add(allowed);
            }
        }

        var notes = new List<string>();
        foreach (PathRule rule in profile.AllowedFiles)
        {
            if (!used.Contains(rule))
            {
                notes.Add($"The allow rule {rule.Pattern.Text} matches no file.");
            }
        }

        string scope = $"{paths.Length} files, {profile.AllowedFiles.Count} allow rules, {rules.DeniedFiles.Count} deny rules.";
        return new CheckReport(profile.FilesCheckName, scope, problems, notes);
    }

    private static PathRule? FirstMatch(IReadOnlyList<PathRule> rules, string path)
    {
        foreach (PathRule rule in rules)
        {
            if (rule.Pattern.Matches(path))
            {
                return rule;
            }
        }
        return null;
    }

    // The package tool writes one path in the package on each line, with "\" between its parts. The check uses "/".
    private static string[] ReadList(string listPath)
    {
        var paths = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in File.ReadAllLines(listPath))
        {
            string path = line.Trim().Replace('\\', '/');
            if (path.Length == 0)
            {
                continue;
            }
            if (!IsPlainPath(path))
            {
                throw new ConfigurationException($"The list of files has a line that is not a path in the package: {line.Trim()}");
            }
            if (!seen.Add(path))
            {
                throw new ConfigurationException($"The list of files names {path} twice.");
            }
            paths.Add(path);
        }
        if (paths.Count == 0)
        {
            throw new ConfigurationException("The list of files is empty, and a package has files.");
        }
        return paths.ToArray();
    }

    private static bool IsPlainPath(string path)
    {
        foreach (string part in path.Split('/'))
        {
            if (part.Length == 0 || part == "." || part == ".." || part.Contains(':'))
            {
                return false;
            }
        }
        return true;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace UnityBuild.Packages;

/// <summary>
/// The files that the Package Manager of Unity 6000.3 leaves out when it copies a Git package out of its checkout:
/// COMMON_IGNORE_LIST of lib/private/utilities/custom-packlist.mts, matched without case, as the "ignore" module
/// matches it. A rule that matches a folder also leaves out everything in the folder.
/// </summary>
internal static class UnityPackList
{
    // Patterns without "/" and the patterns "**/name", in any folder.
    private static readonly string[] NamesAtAnyLevel = { ".npmignore", ".gitignore", ".git", ".svn", ".hg", "CVS", "npm-debug.log", ".npmrc", ".DS_Store" };

    // Patterns that start with "/": only at the package root.
    private static readonly string[] NamesAtRoot = { ".lock-wscript", "package-lock.json", "yarn.lock" };

    /// <summary>True when Unity leaves out the file or folder with this path, relative to the package folder, one name per item.</summary>
    public static bool Excludes(IReadOnlyList<string> names)
    {
        string first = names[0];
        bool atRoot = NamesAtRoot.Contains(first, StringComparer.OrdinalIgnoreCase)
            || first.StartsWith(".wafpickle-", StringComparison.OrdinalIgnoreCase)
            || (names.Count > 1 && first.Equals("build", StringComparison.OrdinalIgnoreCase) && names[1].Equals("config.gypi", StringComparison.OrdinalIgnoreCase))
            || (names.Count > 1 && first.Equals("archived-packages", StringComparison.OrdinalIgnoreCase));
        return atRoot || names.Any(ExcludedAtAnyLevel);
    }

    // "._*", "*.orig" and ".*.swp" match one name; the "*" stays inside it.
    private static bool ExcludedAtAnyLevel(string name)
    {
        return NamesAtAnyLevel.Contains(name, StringComparer.OrdinalIgnoreCase)
            || name.StartsWith("._", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".orig", StringComparison.OrdinalIgnoreCase)
            || (name.Length > 4 && name.StartsWith('.') && name.EndsWith(".swp", StringComparison.OrdinalIgnoreCase));
    }
}

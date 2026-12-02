// A pattern for the paths of the files in a package, with the wildcards *, ? and **, as the rules file writes them.
using System;
using System.Text;
using System.Text.RegularExpressions;

namespace ReleaseCheck;

/// <summary>
/// A pattern for a path in a package, such as "XBOX-Unity-NetRumble_Data/Plugins/x86_64/*.dll". The parts of a path are
/// separated by "/", and the match ignores case, as Windows does.
/// </summary>
/// <remarks>
/// "*" matches any characters in one part of the path, and "?" matches one character in one part. "**/" matches any number
/// of whole folders, also none, and "/**" at the end matches everything below a folder. Any other character matches itself.
/// </remarks>
internal sealed class PathPattern
{
    private readonly Regex _regex;

    public PathPattern(string pattern)
    {
        Text = pattern;
        _regex = new Regex(ToRegex(pattern), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    /// <summary>The pattern as the rules file writes it.</summary>
    public string Text { get; }

    /// <summary>True when the pattern matches the whole of <paramref name="path"/>, a path with "/" between its parts.</summary>
    public bool Matches(string path) => _regex.IsMatch(path);

    private static string ToRegex(string pattern)
    {
        if (pattern.Length == 0 || pattern.StartsWith('/') || pattern.EndsWith('/') || pattern.Contains('\\'))
        {
            throw new ConfigurationException($"The pattern '{pattern}' must be a path in the package, with '/' between its parts, and no '/' at its start or end.");
        }

        var regex = new StringBuilder("^");
        int i = 0;
        while (i < pattern.Length)
        {
            if (pattern[i] == '*' && i + 1 < pattern.Length && pattern[i + 1] == '*')
            {
                bool startsPart = i == 0 || pattern[i - 1] == '/';
                if (startsPart && i + 2 < pattern.Length && pattern[i + 2] == '/')
                {
                    regex.Append("(?:[^/]+/)*");
                    i += 3;
                    continue;
                }
                if (startsPart && i + 2 == pattern.Length && i > 0)
                {
                    // "folder/**": everything below the folder. The '/' before it is already in the expression.
                    regex.Append(".+");
                    i += 2;
                    continue;
                }
                throw new ConfigurationException($"In the pattern '{pattern}', '**' must stand for whole folders: '**/' at the start or after a '/', or '/**' at the end.");
            }

            regex.Append(pattern[i] switch
            {
                '*' => "[^/]*",
                '?' => "[^/]",
                _ => Regex.Escape(pattern[i].ToString()),
            });
            i++;
        }
        regex.Append('$');
        return regex.ToString();
    }
}

/// <summary>A rule of the rules file: a pattern and the reason for it, which a finding shows.</summary>
internal sealed class PathRule
{
    public PathRule(PathPattern pattern, string why)
    {
        Pattern = pattern;
        Why = why;
    }

    public PathPattern Pattern { get; }

    public string Why { get; }
}

using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityBuild.Infrastructure;

namespace UnityBuild.Packages;

/// <summary>
/// One value split around its user information: the start ("scheme://" or nothing), the user information or null, and
/// the rest. <see cref="Redacted"/> has "***" in place of the user information.
/// </summary>
internal sealed record UserInfoSplit(string Start, string? UserInfo, string Rest)
{
    public bool HasAuthority => Start.Length > 0;

    public string Redacted => UserInfo is null ? Start + Rest : Start + UrlRedaction.Mask + "@" + Rest;
}

/// <summary>
/// Removes the user information of URLs by their structure, before a value or a text goes to the console, the log or
/// the report. In a URL with an authority ("scheme://"), the user information is everything between "//" and the last
/// "@" of the authority. A local path, which starts with a drive letter or with "file:" without "//", has none. In every
/// other value, such as the SCP-like "user@host:path", it is everything before the last "@". User information can hold
/// quotes and white space, so no other character ends it. The build does not show a value that it cannot split safely.
/// </summary>
internal static class UrlRedaction
{
    public const string Mask = "***";

    /// <summary>The text that stands in a message for a value that the build cannot split safely.</summary>
    public const string Hidden = "(a value that the build does not show, because it cannot remove its user information safely)";

    private static readonly Regex AuthorityStart = new(@"^[A-Za-z][A-Za-z0-9+.-]*://", RegexOptions.CultureInvariant);

    // A Unity local path ("file:" without "//", as in package-id.js) or a Windows path with a drive letter.
    private static readonly Regex LocalPath = new(@"^(?:file:(?!//)|[A-Za-z]:[\\/])", RegexOptions.CultureInvariant);

    // A word of free text that holds an "@".
    private static readonly Regex WordWithAt = new(@"\S*@\S*", RegexOptions.CultureInvariant);

    // The authority of a URL ends at the first of these characters (RFC 3986; a URL parser also reads "\" as "/").
    private static readonly char[] AuthorityEnd = { '/', '\\', '?', '#' };

    /// <summary>
    /// Splits one value around its user information. False for a value with a control character, and for a URL with
    /// an "@" after its authority: an unescaped "/", "\", "?" or "#" in a user name or a password ends the authority
    /// early, so the build cannot tell which part is the user information.
    /// </summary>
    public static bool TrySplit(string value, out UserInfoSplit split)
    {
        split = new UserInfoSplit(string.Empty, null, string.Empty);
        if (value.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029'))
        {
            return false;
        }
        Match authority = AuthorityStart.Match(value);
        if (!authority.Success)
        {
            int last = LocalPath.IsMatch(value) ? -1 : value.LastIndexOf('@');
            split = last < 0 ? new UserInfoSplit(string.Empty, null, value) : new UserInfoSplit(string.Empty, value[..last], value[(last + 1)..]);
            return true;
        }
        int start = authority.Length;
        int end = AuthorityEndIndex(value, start);
        if (value.IndexOf('@', end) >= 0)
        {
            return false;
        }
        int at = value.AsSpan(start, end - start).LastIndexOf('@');
        split = at < 0
            ? new UserInfoSplit(value[..start], null, value[start..])
            : new UserInfoSplit(value[..start], value[start..(start + at)], value[(start + at + 1)..]);
        return true;
    }

    /// <summary>One value without its user information, or <see cref="Hidden"/>.</summary>
    public static string Redact(string value)
    {
        return TrySplit(value, out UserInfoSplit split) ? split.Redacted : Hidden;
    }

    /// <summary>One value for a message: in quotes and without its user information, or <see cref="Hidden"/>.</summary>
    public static string ForMessage(string value)
    {
        return TrySplit(value, out UserInfoSplit split) ? FileNames.Display(split.Redacted) : Hidden;
    }

    /// <summary>
    /// One line of free text, such as the output of Git. Each URL authority loses everything between "//" and its last
    /// "@", even across quotes and white space. Then each word with an "@" loses everything before its last "@", or,
    /// in a word with "//", everything between "//" and that "@".
    /// </summary>
    public static string RedactLine(string line)
    {
        var text = new StringBuilder(line.Length);
        int copied = 0;
        for (int slashes = line.IndexOf("://", StringComparison.Ordinal); slashes >= 0; slashes = line.IndexOf("://", copied, StringComparison.Ordinal))
        {
            int start = slashes + 3;
            int at = line.AsSpan(start, AuthorityEndIndex(line, start) - start).LastIndexOf('@');
            text.Append(line, copied, start - copied);
            if (at >= 0)
            {
                text.Append(Mask);
            }
            copied = at >= 0 ? start + at : start;
        }
        text.Append(line, copied, line.Length - copied);
        return WordWithAt.Replace(text.ToString(), word => RedactWord(word.Value));
    }

    private static string RedactWord(string word)
    {
        int last = word.LastIndexOf('@');
        int slashes = word.IndexOf("://", StringComparison.Ordinal);
        return slashes >= 0 && last > slashes
            ? word[..(slashes + 3)] + Mask + word[last..]
            : Mask + word[last..];
    }

    private static int AuthorityEndIndex(string text, int start)
    {
        int end = text.IndexOfAny(AuthorityEnd, start);
        return end < 0 ? text.Length : end;
    }
}

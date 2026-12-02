using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace IlScan.Text;

/// <summary>RFC 4180 CSV writer (CRLF row endings, quotes only when needed).</summary>
public sealed class CsvWriter : IDisposable
{
    private const string RowEnd = "\r\n";
    private static readonly char[] CharactersNeedingQuotes = [',', '"', '\r', '\n'];
    private readonly StreamWriter _writer;

    public CsvWriter(string path) => _writer = new StreamWriter(path, false, new UTF8Encoding(false));

    public void WriteRow(IEnumerable<string> fields)
    {
        _writer.Write(string.Join(",", fields.Select(Escape)));
        _writer.Write(RowEnd);
    }

    public void Dispose() => _writer.Dispose();

    private static string Escape(string field) =>
        field.IndexOfAny(CharactersNeedingQuotes) < 0 ? field : "\"" + field.Replace("\"", "\"\"") + "\"";
}

/// <summary>Markdown text helpers for GitHub-flavored tables.</summary>
public static class Markdown
{
    private const char Backtick = '`';
    private const string TabReplacement = "    ";

    /// <summary>Inline code span that is safe inside a table cell.</summary>
    public static string Code(string text)
    {
        string flat = Flatten(text);
        if (flat.Length == 0)
        {
            return string.Empty;
        }

        string fence = new(Backtick, LongestBacktickRun(flat) + 1);
        string padding = flat[0] == Backtick || flat[^1] == Backtick ? " " : string.Empty;
        return fence + padding + EscapePipes(flat) + padding + fence;
    }

    /// <summary>Plain text for a table cell or paragraph: pipes escaped, angle brackets as entities, one line.</summary>
    public static string Cell(string text) =>
        EscapePipes(Flatten(text)).Replace("<", "&lt;").Replace(">", "&gt;");

    /// <summary>Code span, or the word "none" for empty text.</summary>
    public static string CodeOrNone(string text) => text.Length == 0 ? "none" : Code(text);

    /// <summary>Autolink, so that no URL is bare (markdownlint MD034).</summary>
    public static string Link(string url) => "<" + url + ">";

    /// <summary>Repository-relative path with forward slashes.</summary>
    public static string RepoPath(string relativePath) => relativePath.Replace('\\', '/');

    public static string Row(IEnumerable<string> cells) => "| " + string.Join(" | ", cells) + " |";

    public static string Separator(int columns) => "|" + string.Concat(Enumerable.Repeat("---|", columns));

    private static string Flatten(string text) => text.Replace("\r", " ").Replace("\n", " ").Replace("\t", TabReplacement);

    private static string EscapePipes(string text) => text.Replace("|", "\\|");

    private static int LongestBacktickRun(string text)
    {
        int longest = 0;
        int current = 0;
        foreach (char c in text)
        {
            current = c == Backtick ? current + 1 : 0;
            longest = Math.Max(longest, current);
        }

        return longest;
    }
}

/// <summary>
/// Writes generated Markdown with normalized whitespace: no trailing spaces, no repeated blank lines outside
/// code fences, and exactly one newline at the end (markdownlint MD009, MD012, MD047).
/// </summary>
public static class MarkdownFile
{
    private const string Fence = "```";

    public static void Write(string path, string content)
    {
        var lines = new List<string>();
        bool insideFence = false;
        foreach (string raw in content.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.TrimEnd();
            if (line.StartsWith(Fence, StringComparison.Ordinal))
            {
                insideFence = !insideFence;
            }

            bool repeatedBlank = line.Length == 0 && lines.Count > 0 && lines[^1].Length == 0;
            if (!repeatedBlank || insideFence)
            {
                lines.Add(line);
            }
        }

        File.WriteAllText(path, string.Join("\n", TrimBlankEdges(lines)) + "\n", new UTF8Encoding(false));
    }

    private static IEnumerable<string> TrimBlankEdges(List<string> lines) =>
        lines.SkipWhile(line => line.Length == 0).Reverse().SkipWhile(line => line.Length == 0).Reverse();
}

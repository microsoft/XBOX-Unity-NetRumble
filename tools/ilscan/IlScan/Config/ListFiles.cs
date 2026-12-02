using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace IlScan.Config;

/// <summary>Reads list files: one entry per line, such as the reference paths that a build passed to the compiler.</summary>
public static class ListFiles
{
    private const RegexOptions OptionPatternOptions = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture;

    private static readonly Regex ReferenceOptionStart = new(@"^[-/](?:r|reference):", OptionPatternOptions);

    // One reference per option, as Unity and the Editorless build write them: -r:"path", /r:path or -reference:"path".
    private static readonly Regex ReferenceOption = new(@"^[-/](?:r|reference):(?:""(?<path>[^""]+)""|(?<path>[^""\s]+))$", OptionPatternOptions);

    /// <summary>The trimmed, non-empty lines of <paramref name="path"/>. CRLF and LF line endings both work.</summary>
    public static IReadOnlyList<string> ReadLines(string path)
    {
        try
        {
            return File.ReadAllLines(path).Select(line => line.Trim()).Where(line => line.Length > 0).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ScanException($"Cannot read {path}: {ex.Message}");
        }
    }

    /// <summary>The reference paths of a compiler response file. A reference option that names more than one path is an error.</summary>
    public static IReadOnlyList<string> ReadResponseFileReferences(string path)
    {
        var references = new List<string>();
        foreach (string line in ReadLines(path).Where(line => ReferenceOptionStart.IsMatch(line)))
        {
            Match match = ReferenceOption.Match(line);
            if (!match.Success)
            {
                throw new ScanException($"{path}: cannot read the reference option '{line}'. Write one path per option, in quotes when it has spaces.");
            }

            references.Add(match.Groups["path"].Value);
        }

        return references;
    }
}

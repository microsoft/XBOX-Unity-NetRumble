// The result of one check: what it checked, each problem that fails it, and notes that do not fail it.
using System.Collections.Generic;
using System.IO;

namespace ReleaseCheck;

/// <summary>The result of one check. Each problem fails the check. A note only informs.</summary>
internal sealed class CheckReport
{
    private readonly string[] _problems;
    private readonly string[] _notes;

    /// <param name="name">The name of the check, for the summary.</param>
    /// <param name="scope">What the check covered, such as the number of files, for the summary.</param>
    /// <param name="problems">The problems. Each one fails the check.</param>
    /// <param name="notes">The notes, which do not fail the check.</param>
    public CheckReport(string name, string scope, IEnumerable<string> problems, IEnumerable<string> notes)
    {
        Name = name;
        Scope = scope;
        _problems = new List<string>(problems).ToArray();
        _notes = new List<string>(notes).ToArray();
    }

    public string Name { get; }

    public string Scope { get; }

    /// <summary>True when the check found no problem.</summary>
    public bool Passed => _problems.Length == 0;

    public void WriteTo(TextWriter output)
    {
        foreach (string note in _notes)
        {
            output.WriteLine($"  note: {note}");
        }
        foreach (string problem in _problems)
        {
            output.WriteLine($"  problem: {problem}");
        }
        string result = Passed ? "PASS" : $"FAIL ({_problems.Length} problems)";
        output.WriteLine($"{Name}: {result}. {Scope}");
    }
}

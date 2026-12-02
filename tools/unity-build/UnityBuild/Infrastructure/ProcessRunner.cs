using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace UnityBuild.Infrastructure;

/// <summary>The exit code, all output lines in the order they came, and the standard output lines alone.</summary>
internal sealed record ProcessResult(int ExitCode, IReadOnlyList<string> OutputLines, IReadOnlyList<string> StandardOutputLines);

/// <summary>Runs an external program with an argument list. No shell parses the arguments, and the program can read no input.</summary>
internal static class ProcessRunner
{
    /// <param name="environment">The variables to set for the program. A null value removes the variable.</param>
    public static ProcessResult Run(string fileName, IEnumerable<string> arguments, string workingDirectory, IReadOnlyDictionary<string, string?> environment)
    {
        var startInfo = new ProcessStartInfo(fileName)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }
        foreach (KeyValuePair<string, string?> pair in environment)
        {
            if (pair.Value is null)
            {
                startInfo.Environment.Remove(pair.Key);
            }
            else
            {
                startInfo.Environment[pair.Key] = pair.Value;
            }
        }

        var lines = new List<string>();
        var standardOutput = new List<string>();
        using var process = new Process { StartInfo = startInfo };
        process.OutputDataReceived += (_, e) => Append(lines, standardOutput, e.Data);
        process.ErrorDataReceived += (_, e) => Append(lines, null, e.Data);
        process.Start();
        // A program that waits for input gets the end of the input at once.
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();
        lock (lines)
        {
            return new ProcessResult(process.ExitCode, lines.ToArray(), standardOutput.ToArray());
        }
    }

    private static void Append(List<string> lines, List<string>? standardOutput, string? line)
    {
        if (line is null)
        {
            return;
        }
        lock (lines)
        {
            lines.Add(line);
            standardOutput?.Add(line);
        }
    }
}

// The pieces that every check shares: the exit codes, the configuration error, and the contract of a check.
using System;

namespace ReleaseCheck;

/// <summary>The exit codes of the tool.</summary>
internal static class ExitCodes
{
    public const int Pass = 0;
    public const int CheckFailed = 1;
    public const int ConfigurationError = 2;
}

/// <summary>A problem of the command line, the rules or the inputs, which keeps a check from judging the release.</summary>
internal sealed class ConfigurationException : Exception
{
    public ConfigurationException(string message)
        : base(message)
    {
    }
}

/// <summary>One check of the tool, which a command of the command line runs.</summary>
internal interface ICheck
{
    /// <summary>The command that runs the check.</summary>
    string Command { get; }

    /// <summary>The options of the command, for the usage text.</summary>
    string Usage { get; }

    /// <summary>Runs the check with the options of <paramref name="commandLine"/> and the rules.</summary>
    CheckReport Run(CommandLine commandLine, ReleaseRules rules);
}

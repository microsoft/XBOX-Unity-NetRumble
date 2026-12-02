// The command line of the tool: a command, then options that each take one value.
using System;
using System.Collections.Generic;

namespace ReleaseCheck;

/// <summary>The parsed command line: the command and the value of each option.</summary>
internal sealed class CommandLine
{
    /// <summary>The option that names the rules file. Every command needs it.</summary>
    public const string RulesOption = "--rules";

    private readonly Dictionary<string, string> _options;

    private CommandLine(string command, Dictionary<string, string> options, bool showHelp)
    {
        Command = command;
        _options = options;
        ShowHelp = showHelp;
    }

    /// <summary>The command, such as "files".</summary>
    public string Command { get; }

    /// <summary>True when the command line asks for the usage text.</summary>
    public bool ShowHelp { get; }

    /// <summary>Parses the arguments: a command, then pairs of an option that starts with "--" and its value.</summary>
    public static CommandLine Parse(IReadOnlyList<string> args)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        if (args.Count == 0 || args[0] is "--help" or "-h" or "-?")
        {
            return new CommandLine(string.Empty, options, showHelp: true);
        }
        if (args[0].StartsWith("-", StringComparison.Ordinal))
        {
            throw new ConfigurationException($"The first argument must be a command, not '{args[0]}'.");
        }

        for (int i = 1; i < args.Count; i++)
        {
            string name = args[i];
            if (!name.StartsWith("--", StringComparison.Ordinal))
            {
                throw new ConfigurationException($"Unknown argument '{name}'.");
            }
            if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal) || args[i + 1].Trim().Length == 0)
            {
                throw new ConfigurationException($"{name} needs a value.");
            }
            if (!options.TryAdd(name, args[++i]))
            {
                throw new ConfigurationException($"{name} appears twice.");
            }
        }
        return new CommandLine(args[0], options, showHelp: false);
    }

    /// <summary>The value of an option that the command needs.</summary>
    public string Required(string option)
        => _options.TryGetValue(option, out string? value) ? value : throw new ConfigurationException($"The command {Command} needs {option}.");

    /// <summary>The value of an option, or null when the command line does not have it.</summary>
    public string? Optional(string option) => _options.TryGetValue(option, out string? value) ? value : null;
}

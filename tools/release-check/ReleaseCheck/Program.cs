// The entry point of NetRumble's release checks: it parses the command line, loads the rules and runs one check.
using System;
using System.Collections.Generic;
using System.IO;

namespace ReleaseCheck;

internal static class Program
{
    // Each check that the tool can run, by the name of its command.
    private static readonly IReadOnlyList<ICheck> Checks = new ICheck[]
    {
        new PackageFileCheck(),
        new CodeCheck(),
        new BuildCheck(),
    };

    public static int Main(string[] args)
    {
        CommandLine commandLine;
        try
        {
            commandLine = CommandLine.Parse(args);
        }
        catch (ConfigurationException e)
        {
            Console.Error.WriteLine(e.Message);
            Console.Error.WriteLine(Usage());
            return ExitCodes.ConfigurationError;
        }
        if (commandLine.ShowHelp)
        {
            Console.WriteLine(Usage());
            return ExitCodes.Pass;
        }

        try
        {
            ICheck check = Find(commandLine.Command);
            ReleaseRules rules = ReleaseRules.Load(commandLine.Required(CommandLine.RulesOption));
            CheckReport report = check.Run(commandLine, rules);
            report.WriteTo(Console.Out);
            return report.Passed ? ExitCodes.Pass : ExitCodes.CheckFailed;
        }
        catch (ConfigurationException e)
        {
            Console.Error.WriteLine($"Configuration error: {e.Message}");
            return ExitCodes.ConfigurationError;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // An environment failure, such as a missing or locked file. The tool cannot judge the release, so it does not pass.
            Console.Error.WriteLine($"Environment error: {e.GetType().Name}: {e.Message}");
            return ExitCodes.ConfigurationError;
        }
    }

    private static ICheck Find(string command)
    {
        foreach (ICheck check in Checks)
        {
            if (string.Equals(check.Command, command, StringComparison.Ordinal))
            {
                return check;
            }
        }
        throw new ConfigurationException($"Unknown command '{command}'.\n{Usage()}");
    }

    private static string Usage()
    {
        var usage = new System.Text.StringBuilder();
        usage.AppendLine("Usage: ReleaseCheck <command> --rules <release-rules.json> [options]");
        foreach (ICheck check in Checks)
        {
            usage.AppendLine($"  {check.Command} {check.Usage}");
        }
        usage.Append("Exit codes: 0 = the check passed, 1 = the check failed, 2 = configuration or environment error.");
        return usage.ToString();
    }
}

using System;
using System.IO;
using UnityBuild.Infrastructure;
using UnityBuild.Reports;

namespace UnityBuild;

internal static class Program
{
    public static int Main(string[] args)
    {
        CommandLine options;
        try
        {
            options = CommandLine.Parse(args);
        }
        catch (BuildConfigurationException e)
        {
            Console.Error.WriteLine(e.Message);
            Console.Error.WriteLine(CommandLine.Usage);
            return ExitCodes.ConfigurationError;
        }
        if (options.ShowHelp)
        {
            Console.WriteLine(CommandLine.Usage);
            return ExitCodes.Success;
        }

        RetryingFileSystem fileSystem = new(Console.Out);
        OutputFolder output;
        try
        {
            output = OutputFolder.Claim(options.OutDir, fileSystem);
        }
        catch (BuildConfigurationException e)
        {
            Console.Error.WriteLine(e.Message);
            return ExitCodes.ConfigurationError;
        }

        BuildReport report;
        try
        {
            report = new BuildRun(options, Console.Out, fileSystem).Execute(output);
        }
        catch (BuildConfigurationException e)
        {
            Console.Error.WriteLine($"Configuration or environment error: {e.Message}");
            report = BuildReport.ConfigurationError(BuildRun.ToolName, Path.GetFullPath(options.ProjectRoot), ExitCodes.ConfigurationError, e.Message);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.Net.Http.HttpRequestException)
        {
            // An environment failure, such as a locked file or a missing program. The full exception helps to find it.
            Console.Error.WriteLine($"Tool error: {e}");
            report = BuildReport.ConfigurationError(BuildRun.ToolName, Path.GetFullPath(options.ProjectRoot), ExitCodes.ConfigurationError, $"{e.GetType().Name}: {e.Message}");
        }

        string json;
        string markdown;
        try
        {
            (json, markdown) = ReportWriter.Write(report, output.ReportDir, fileSystem);
        }
        catch (BuildConfigurationException e)
        {
            Console.Error.WriteLine($"The report could not be written: {e.Message}");
            return ExitCodes.ConfigurationError;
        }
        Console.WriteLine($"Result: {report.Result} (exit code {report.ExitCode}).");
        foreach (ReportProfile profile in report.Profiles)
        {
            foreach (string reason in profile.FailureReasons)
            {
                Console.WriteLine($"  {profile.Name}: {reason}");
            }
        }
        Console.WriteLine($"Report: {markdown}");
        Console.WriteLine($"Report data: {json}");
        return report.ExitCode;
    }
}

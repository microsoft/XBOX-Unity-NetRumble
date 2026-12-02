using System;
using System.IO;
using AllocGate.Reports;
using IlScan;

namespace AllocGate;

internal static class Program
{
    private const int ExitPass = 0;
    private const int ExitFail = 1;
    private const int ExitError = 2;
    private const string MarkdownReportName = "alloc-gate-report.md";
    private const string JsonReportName = "alloc-gate-report.json";

    public static int Main(string[] args)
    {
        try
        {
            GateOptions options = GateOptions.Parse(args);
            GateResult result = new GateAnalysis(GateInputs.Load(options), options).Run();
            Directory.CreateDirectory(options.OutputDirectory);
            string markdown = Path.Combine(options.OutputDirectory, MarkdownReportName);
            string json = Path.Combine(options.OutputDirectory, JsonReportName);
            MarkdownReport.Write(markdown, result);
            JsonReport.Write(json, result);
            ConsoleSummary.Print(result, markdown, json);
            return result.Passed ? ExitPass : ExitFail;
        }
        catch (ScanException ex)
        {
            Console.Error.WriteLine("AllocGate error: " + ex.Message);
            return ExitError;
        }
    }
}

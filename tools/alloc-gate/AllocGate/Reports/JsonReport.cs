using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AllocGate.Config;
using AllocGate.Findings;
using IlScan.IL;

namespace AllocGate.Reports;

/// <summary>Writes the JSON report of one gate run. The file has no timestamps, so the same inputs give the same file.</summary>
internal static class JsonReport
{
    private const string WindowsNewLine = "\r\n";
    private const string NewLine = "\n";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static void Write(string path, GateResult result)
    {
        string json = JsonSerializer.Serialize(ToDocument(result), Options).Replace(WindowsNewLine, NewLine);
        File.WriteAllText(path, json + NewLine, new UTF8Encoding(false));
    }

    private static ReportDocument ToDocument(GateResult result) => new(
        result.Passed ? "pass" : "fail",
        result.FailedCount,
        result.StaleRuleCount,
        result.FailedBuildCount,
        result.ConfigPath,
        result.ConfigDescription,
        result.AllowListPath,
        result.BuildResultPath,
        result.ClassLibrary,
        result.BoundFiles,
        result.Assemblies,
        result.UnbuiltAssemblies,
        result.SdkAssemblies,
        result.EntryPoints,
        result.Findings.Select(ToFinding).ToList(),
        result.Rules.Select(rule => new RuleDocument(rule.Index + 1, rule.Rule.Case, rule.Rule.Reason, rule.Matches, rule.IsStale)).ToList(),
        result.SetLastErrorCalls.Select(report => new SetLastErrorDocument(report.Call.CallerName, OperandFormatter.Label(report.Call.ILOffset), report.Call.Target,
            report.Reach.Chain)).ToList(),
        result.SdkCalls.Select(ToSdkCall).ToList(),
        result.Unfollowed.Select(group => new UnfollowedDocument(group.Reason.ToString(), group.Target, group.TargetAssembly, group.CallSites, group.ExampleChain)).ToList(),
        result.Declarations);

    private static SdkCallDocument ToSdkCall(SdkCallReport report)
    {
        SdkCall call = report.Call;
        return new SdkCallDocument(
            call.CallerName,
            OperandFormatter.Label(call.ILOffset),
            call.OpCode,
            call.SdkAssembly,
            call.SdkMethod,
            call.Once,
            call.OnceReason,
            call.ExceptionPath,
            call.File,
            call.Line,
            report.Reach.EntryPoints,
            report.Reach.Depth,
            report.Reach.Chain);
    }

    private static FindingDocument ToFinding(JudgedFinding judged)
    {
        Finding finding = judged.Finding;
        return new FindingDocument(
            judged.Status,
            finding.Origin,
            finding.Method.Module.AssemblyName,
            finding.MethodName,
            finding.AtInstruction ? OperandFormatter.Label(finding.ILOffset) : string.Empty,
            finding.OpCode,
            finding.Category,
            finding.Operand,
            finding.Note,
            finding.Problems,
            finding.Once,
            finding.OnceReason,
            finding.ExceptionPath,
            finding.File,
            finding.Line,
            judged.Reach.EntryPoints,
            judged.Reach.Depth,
            judged.Reach.Chain,
            judged.RuleIndex < 0 ? null : judged.RuleIndex + 1);
    }

    private sealed record ReportDocument(
        string Result,
        int FailedFindings,
        int StaleRules,
        int FailedBuilds,
        string Configuration,
        string? Description,
        string AllowList,
        string? BuildResult,
        string ClassLibrary,
        int? BoundFiles,
        IReadOnlyList<AssemblyInput> Assemblies,
        IReadOnlyList<UnbuiltAssembly> UnbuiltAssemblies,
        IReadOnlyList<string> SdkAssemblies,
        IReadOnlyList<EntryPointSummary> EntryPoints,
        IReadOnlyList<FindingDocument> Findings,
        IReadOnlyList<RuleDocument> Rules,
        IReadOnlyList<SetLastErrorDocument> SetLastErrorCalls,
        IReadOnlyList<SdkCallDocument> SdkCalls,
        IReadOnlyList<UnfollowedDocument> UnfollowedCalls,
        IReadOnlyList<PInvokeDeclaration> PInvokeDeclarations);

    private sealed record FindingDocument(
        FindingStatus Status,
        FindingOrigin Origin,
        string Assembly,
        string Method,
        string IlOffset,
        string OpCode,
        string Category,
        string Operand,
        string Note,
        IReadOnlyList<string> Problems,
        bool Once,
        string OnceReason,
        bool ExceptionPath,
        string File,
        int Line,
        IReadOnlyList<string> EntryPoints,
        int Depth,
        string Chain,
        int? Rule);

    private sealed record RuleDocument(int Rule, string Case, string Reason, int Matches, bool Stale);

    private sealed record SetLastErrorDocument(string Caller, string IlOffset, string Declaration, string Chain);

    private sealed record SdkCallDocument(
        string Caller,
        string IlOffset,
        string OpCode,
        string Assembly,
        string SdkMethod,
        bool Once,
        string OnceReason,
        bool ExceptionPath,
        string File,
        int Line,
        IReadOnlyList<string> EntryPoints,
        int Depth,
        string Chain);

    private sealed record UnfollowedDocument(string Reason, string Target, string Assembly, int CallSites, string ExampleChain);
}

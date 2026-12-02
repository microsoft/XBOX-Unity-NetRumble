using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using AllocGate.Config;
using AllocGate.Findings;
using AllocGate.Rules;
using IlScan.Debugging;
using IlScan.Graph;
using IlScan.IL;
using IlScan.Text;

namespace AllocGate.Reports;

/// <summary>Writes the Markdown report of one gate run.</summary>
internal static class MarkdownReport
{
    private const string Yes = "yes";
    private const string No = "no";

    private static readonly string[] Limits =
    [
        "This is static evidence. Nothing ran: no player, no Editor and no game.",
        "A finding proves that an allocating IL instruction exists and that a call chain reaches it. It does not prove that the instruction runs, or how often.",
        "IL2CPP turns this IL into C++. The C++ output is not scanned. Allocations inside the IL2CPP runtime and inside native code are not seen.",
        "The class-library walk follows only calls whose target the IL names exactly. The \"Calls that the walk did not follow\" section lists the others.",
        "The walk does not check class-library code on exception paths, class-library static constructors, or delegates that the class library creates.",
        "Class-library methods are scanned once per method, not once per generic type argument. A \"boxing-generic\" site allocates only for a value-type argument.",
        "Marshaling is checked from the P/Invoke declaration. The marshaling code that IL2CPP writes is not scanned.",
        "The code of the SDK assemblies is not scanned. The \"SDK calls\" section lists the hot-path calls into it. A separate measurement covers the SDK's garbage.",
    ];

    public static void Write(string path, GateResult result)
    {
        var text = new StringBuilder();
        text.AppendLine("# Allocation gate report").AppendLine();
        AppendResult(text, result);
        AppendInputs(text, result);
        AppendSummary(text, result);
        AppendEntryPoints(text, result);
        AppendFindings(text, result, FindingStatus.Failed, "Failing findings", "No rule allows these findings, so each one fails the gate.");
        AppendStaleRules(text, result);
        AppendFindings(text, result, FindingStatus.Allowed, "Allowed findings", "An allow-list rule allows each of these findings.");
        AppendSetLastError(text, result);
        AppendSdkCalls(text, result);
        AppendFindings(text, result, FindingStatus.ExceptionPath, "Class-library sites on exception paths (not judged)",
            "These class-library sites run only when an exception is thrown or handled. The gate lists them and does not judge them.");
        AppendFindings(text, result, FindingStatus.TransientBox, "Class-library boxes that are only tested or unboxed (not judged)",
            "The next instruction only tests each of these boxes for null, or unboxes it again, so the boxed object never escapes. A compiler can drop such a box, but IL2CPP can still keep it. The gate lists them and does not judge them.");
        AppendUnfollowed(text, result);
        AppendDeclarations(text, result);
        text.AppendLine("## Limits").AppendLine();
        foreach (string limit in Limits)
        {
            text.AppendLine("- " + limit);
        }

        MarkdownFile.Write(path, text.ToString());
    }

    private static void AppendResult(StringBuilder text, GateResult result)
    {
        text.AppendLine(result.Passed
            ? "**Result: PASS.** No finding fails, and every allow-list rule allows at least one finding."
            : $"**Result: FAIL.** {result.FailedCount} findings fail. {result.StaleRuleCount} allow-list rules are stale (they allow no finding)."
                + (result.FailedBuildCount > 0 ? $" {result.FailedBuildCount} The PlayFab adapter assemblies did not build." : string.Empty)).AppendLine();
        if (result.ConfigDescription is string description)
        {
            text.AppendLine("> " + Markdown.Cell(description)).AppendLine();
        }
    }

    private static void AppendInputs(StringBuilder text, GateResult result)
    {
        text.AppendLine("## Inputs").AppendLine();
        AppendHeader(text, "Input", "Value");
        text.AppendLine(Markdown.Row(["Configuration", Markdown.Code(result.ConfigPath)]));
        text.AppendLine(Markdown.Row(["Allow list", $"{Markdown.Code(result.AllowListPath)}, {Number(result.Rules.Count)} rules"
            + (result.AllowListDescription is string description ? ". " + Markdown.Cell(description) : string.Empty)]));
        text.AppendLine(Markdown.Row(["Class library", Markdown.Code(result.ClassLibrary)]));
        if (result.BuildResultPath is string buildResult)
        {
            text.AppendLine(Markdown.Row(["Build result", $"{Markdown.Code(buildResult)}. The gate scans the PlayFab adapter assemblies that the build compiled."]));
        }

        if (result.BoundFiles is int boundFiles)
        {
            text.AppendLine(Markdown.Row(["Bound files", $"{Number(boundFiles)} files that the build result names: the scanned DLLs and PDBs, the references of their compiles, "
                + "and the class library. Each one had its recorded SHA-256 before the analysis."]));
        }

        foreach (AssemblyInput assembly in result.Assemblies)
        {
            text.AppendLine(Markdown.Row(["Scanned assembly", $"{assembly.Name}: {Markdown.Code(assembly.Path)}, SHA-256 `{assembly.Sha256}`"]));
        }

        foreach (UnbuiltAssembly assembly in result.UnbuiltAssemblies)
        {
            text.AppendLine(Markdown.Row([assembly.FailsGate ? "Not built (fails the gate)" : "Not built",
                $"{assembly.Name}: {assembly.Status}. {Markdown.Cell(assembly.Reason)}"]));
        }

        string sdk = result.SdkAssemblies.Count == 0
            ? "none"
            : string.Join(", ", result.SdkAssemblies.Select(Markdown.Code)) + ". The gate does not scan them. It lists each hot-path call into their C# code as an SDK call and does not judge it.";
        text.AppendLine(Markdown.Row(["SDK assemblies", sdk]));
        text.AppendLine();
    }

    private static void AppendSummary(StringBuilder text, GateResult result)
    {
        text.AppendLine("## Summary").AppendLine();
        AppendHeader(text, "Findings", "Scanned assemblies", "Class library");
        foreach (FindingStatus status in Enum.GetValues<FindingStatus>())
        {
            text.AppendLine(Markdown.Row([StatusLabel(status), Count(result, status, FindingOrigin.Scanned), Count(result, status, FindingOrigin.ClassLibrary)]));
        }

        text.AppendLine(Markdown.Row(["Of these: P/Invoke calls that need marshaling", CategoryCount(result, FindingCategories.Marshaling, FindingOrigin.Scanned),
            CategoryCount(result, FindingCategories.Marshaling, FindingOrigin.ClassLibrary)]));
        text.AppendLine(Markdown.Row(["Of these: methods marked [HotPath] without an IL body (no rule can allow them)", CategoryCount(result, FindingCategories.ExternEntryPoint, FindingOrigin.Scanned),
            CategoryCount(result, FindingCategories.ExternEntryPoint, FindingOrigin.ClassLibrary)]));
        text.AppendLine().AppendLine($"Stale allow-list rules: {Number(result.StaleRuleCount)}. "
            + $"SDK calls (listed, not judged): {Number(result.SdkCalls.Count)} call sites to {Number(result.SdkCalls.Select(report => report.Call.SdkMethod).Distinct(StringComparer.Ordinal).Count())} SDK methods. "
            + $"Calls that the walk did not follow: {Number(result.Unfollowed.Sum(group => group.CallSites))} call sites to {Number(result.Unfollowed.Count)} targets.").AppendLine();
    }

    private static void AppendEntryPoints(StringBuilder text, GateResult result)
    {
        text.AppendLine("## Entry points").AppendLine();
        if (result.EntryPoints.Count == 0)
        {
            text.AppendLine("The scanned assemblies have no method marked [HotPath], and the configuration names no entry point. The gate checked nothing.").AppendLine();
            return;
        }

        AppendHeader(text, "Id", "Label", "Source", "Roots", "Reached methods (scanned)", "Reached methods (class library)", "Failing findings");
        foreach (EntryPointSummary entryPoint in result.EntryPoints)
        {
            int failing = result.Findings.Count(finding => finding.Status == FindingStatus.Failed && finding.Reach.EntryPoints.Contains(entryPoint.Id));
            text.AppendLine(Markdown.Row([entryPoint.Id, Markdown.Cell(entryPoint.Label), entryPoint.Source,
                string.Join(", ", entryPoint.Roots.Select(Markdown.Code)), Number(entryPoint.ReachedScanned), Number(entryPoint.ReachedClassLibrary), Number(failing)]));
        }

        text.AppendLine();
    }

    private static void AppendFindings(StringBuilder text, GateResult result, FindingStatus status, string heading, string introduction)
    {
        List<JudgedFinding> findings = result.Findings.Where(finding => finding.Status == status).ToList();
        text.AppendLine($"## {heading} ({Number(findings.Count)})").AppendLine();
        if (findings.Count == 0)
        {
            text.AppendLine("None.").AppendLine();
            return;
        }

        text.AppendLine(introduction).AppendLine();
        bool showRule = status == FindingStatus.Allowed;
        var header = new List<string> { "Where", "Method", "Category", "Operand", "Once", "Exception path", "Entry points", "Depth", "Example chain" };
        if (showRule)
        {
            header.Add("Rule");
        }

        AppendHeader(text, header.ToArray());
        foreach (JudgedFinding judged in findings)
        {
            Finding finding = judged.Finding;
            var cells = new List<string>
            {
                Markdown.Code(Where(finding)),
                Markdown.Code(finding.MethodName),
                finding.Category,
                Operand(finding),
                finding.Once ? $"{Yes} ({finding.OnceReason})" : No,
                finding.ExceptionPath ? Yes : No,
                string.Join(", ", judged.Reach.EntryPoints),
                Number(judged.Reach.Depth),
                Markdown.Code(judged.Reach.Chain),
            };
            if (showRule)
            {
                cells.Add($"{Number(judged.RuleIndex + 1)} ({result.Rules[judged.RuleIndex].Rule.Case})");
            }

            text.AppendLine(Markdown.Row(cells));
        }

        text.AppendLine();
    }

    private static void AppendStaleRules(StringBuilder text, GateResult result)
    {
        List<RuleUse> stale = result.Rules.Where(rule => rule.IsStale).ToList();
        text.AppendLine($"## Stale allow-list rules ({Number(stale.Count)})").AppendLine();
        if (stale.Count == 0)
        {
            text.AppendLine("None. Every rule allows at least one finding.").AppendLine();
            return;
        }

        text.AppendLine("Each of these rules allows no finding. Fix the rule or remove it. Each one fails the gate.").AppendLine();
        AppendHeader(text, "Rule", "Case", "Reason");
        foreach (RuleUse rule in stale)
        {
            text.AppendLine(Markdown.Row([Number(rule.Index + 1), rule.Rule.Case, Markdown.Cell(rule.Rule.Reason)]));
        }

        text.AppendLine();
    }

    private static void AppendSetLastError(StringBuilder text, GateResult result)
    {
        text.AppendLine($"## P/Invoke calls with SetLastError ({Number(result.SetLastErrorCalls.Count)})").AppendLine();
        if (result.SetLastErrorCalls.Count == 0)
        {
            text.AppendLine("None.").AppendLine();
            return;
        }

        text.AppendLine("SetLastError makes the call save the native error code after it returns. That costs a little native time and allocates no managed memory, so it does not fail the gate.").AppendLine();
        AppendHeader(text, "Caller", "IL offset", "Declaration", "Example chain");
        foreach (SetLastErrorReport report in result.SetLastErrorCalls)
        {
            text.AppendLine(Markdown.Row([Markdown.Code(report.Call.CallerName), OperandFormatter.Label(report.Call.ILOffset), Markdown.Code(report.Call.Target), Markdown.Code(report.Reach.Chain)]));
        }

        text.AppendLine();
    }

    private static void AppendSdkCalls(StringBuilder text, GateResult result)
    {
        text.AppendLine($"## SDK calls, listed and not judged ({Number(result.SdkCalls.Count)})").AppendLine();
        if (result.SdkCalls.Count == 0)
        {
            text.AppendLine("None.").AppendLine();
            return;
        }

        text.AppendLine("Each of these calls runs the C# code of an SDK assembly. The gate does not scan that code, so it lists these calls and does not fail them. "
            + "A separate measurement covers the SDK's garbage.").AppendLine();
        AppendHeader(text, "Where", "Caller", "Instruction", "SDK method", "Once", "Exception path", "Entry points", "Depth", "Example chain");
        foreach (SdkCallReport report in result.SdkCalls)
        {
            SdkCall call = report.Call;
            text.AppendLine(Markdown.Row([
                Markdown.Code(Where(call)),
                Markdown.Code(call.CallerName),
                call.OpCode,
                Markdown.Code(call.SdkMethod),
                call.Once ? $"{Yes} ({call.OnceReason})" : No,
                call.ExceptionPath ? Yes : No,
                string.Join(", ", report.Reach.EntryPoints),
                Number(report.Reach.Depth),
                Markdown.Code(report.Reach.Chain),
            ]));
        }

        text.AppendLine();
    }

    private static void AppendUnfollowed(StringBuilder text, GateResult result)
    {
        text.AppendLine($"## Calls that the walk did not follow ({Number(result.Unfollowed.Count)} targets)").AppendLine();
        if (result.Unfollowed.Count == 0)
        {
            text.AppendLine("None.").AppendLine();
            return;
        }

        text.AppendLine("The gate cannot see allocations behind these calls. Reasons: `Virtual` (virtual or interface dispatch), `NoIlBody` (runtime code), "
            + "`DelegateInvoke` (the delegate's target is unknown), `OutsideClassLibrary` (for example UnityEngine), `Unresolved` (no assembly defines the target, "
            + "or a type that decides whether a `constrained.` call to it boxes).").AppendLine();
        AppendHeader(text, "Reason", "Target", "Assembly", "Call sites", "Example chain");
        foreach (UnfollowedGroup group in result.Unfollowed)
        {
            text.AppendLine(Markdown.Row([group.Reason.ToString(), Markdown.Code(group.Target), group.TargetAssembly, Number(group.CallSites), Markdown.Code(group.ExampleChain)]));
        }

        text.AppendLine();
    }

    private static void AppendDeclarations(StringBuilder text, GateResult result)
    {
        List<PInvokeDeclaration> marshaled = result.Declarations.Where(declaration => declaration.Problems.Count > 0).ToList();
        text.AppendLine("## P/Invoke declarations in the scanned assemblies").AppendLine();
        text.AppendLine($"The scanned assemblies declare {Number(result.Declarations.Count)} P/Invoke methods ({Number(result.Declarations.Count(declaration => declaration.IsPublic))} public). "
            + $"{Number(marshaled.Count)} need marshaling ({Number(marshaled.Count(declaration => declaration.IsPublic))} public). "
            + "A declaration fails the gate only when a hot path calls it.").AppendLine();
        if (marshaled.Count == 0)
        {
            return;
        }

        AppendHeader(text, "Assembly", "Declaration", "Public", "Why it needs marshaling");
        foreach (PInvokeDeclaration declaration in marshaled.OrderBy(declaration => declaration.Method, StringComparer.Ordinal))
        {
            text.AppendLine(Markdown.Row([declaration.Assembly, Markdown.Code(declaration.Method), declaration.IsPublic ? Yes : No, Markdown.Cell(string.Join("; ", declaration.Problems))]));
        }

        text.AppendLine();
    }

    private static void AppendHeader(StringBuilder text, params string[] columns) =>
        text.AppendLine(Markdown.Row(columns)).AppendLine(Markdown.Separator(columns.Length));

    private static string Where(Finding finding) => Where(finding.Location, finding.File, finding.Line, finding.Method.Module.AssemblyName,
        finding.AtInstruction ? OperandFormatter.Label(finding.ILOffset) : "declaration");

    private static string Where(SdkCall call) => Where(call.Location, call.File, call.Line, call.Caller.Module.AssemblyName, OperandFormatter.Label(call.ILOffset));

    private static string Where(SourceLocation? location, string file, int line, string assembly, string instruction) => location is SourceLocation known
        ? $"{file}:{(known.IsApproximate ? "~" : string.Empty)}{Number(line)}"
        : $"{assembly} {instruction}";

    private static string Operand(Finding finding)
    {
        string operand = Markdown.Code(finding.Operand);
        string detail = finding.Problems.Count > 0 ? string.Join("; ", finding.Problems) : finding.Note;
        return detail.Length > 0 ? operand + " — " + Markdown.Cell(detail) : operand;
    }

    private static string StatusLabel(FindingStatus status) => status switch
    {
        FindingStatus.Failed => "Fail",
        FindingStatus.Allowed => "Allowed by a rule",
        FindingStatus.ExceptionPath => "Not judged: class-library exception path",
        _ => "Not judged: class-library box that is only tested or unboxed",
    };

    private static string Count(GateResult result, FindingStatus status, FindingOrigin origin) =>
        Number(result.Findings.Count(finding => finding.Status == status && finding.Finding.Origin == origin));

    private static string CategoryCount(GateResult result, string category, FindingOrigin origin) =>
        Number(result.Findings.Count(finding => finding.Finding.Category == category && finding.Finding.Origin == origin));

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}

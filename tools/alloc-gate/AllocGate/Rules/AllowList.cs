using System;
using System.Collections.Generic;
using System.Linq;
using AllocGate.Config;
using AllocGate.Findings;
using IlScan;
using IlScan.Analysis;

namespace AllocGate.Rules;

/// <summary>
/// The validated rules of an allow-list file. A finding is allowed by the first rule whose match fields all match it.
/// A rule must have at least one match field, so that no rule can allow everything by accident.
/// </summary>
internal sealed class AllowList
{
    public const int NoRule = -1;

    private AllowList(IReadOnlyList<AllowRule> rules) => Rules = rules;

    public IReadOnlyList<AllowRule> Rules { get; }

    public static AllowList Validate(AllowListFile file, string path)
    {
        if (file.Rules is null)
        {
            throw new ScanException($"{path}: the file needs a \"rules\" array (it can be empty).");
        }

        for (int i = 0; i < file.Rules.Count; i++)
        {
            string? problem = Problem(file.Rules[i]);
            if (problem is not null)
            {
                throw new ScanException($"{path}: rule {i + 1}: {problem}");
            }
        }

        return new AllowList(file.Rules);
    }

    /// <summary>The index of the first rule that allows <paramref name="finding"/>, or <see cref="NoRule"/>.</summary>
    public int FirstMatch(Finding finding, ViaIndex via)
    {
        for (int i = 0; i < Rules.Count; i++)
        {
            if (Matches(Rules[i], finding, via))
            {
                return i;
            }
        }

        return NoRule;
    }

    private static bool Matches(AllowRule rule, Finding finding, ViaIndex via) =>
        (rule.Method is null || MethodNamePattern.Matches(finding.MethodName, rule.Method))
        && (rule.Category is null || rule.Category == finding.Category)
        && (rule.Operand is null || rule.Operand == finding.Operand)
        && (rule.File is null || rule.File == finding.File)
        && (rule.Line is null || rule.Line == finding.Line)
        && (rule.Once is null || rule.Once == finding.Once)
        && (rule.Via is null || via.OnlyThrough(finding.Method, rule.Via));

    private static string? Problem(AllowRule rule)
    {
        if (rule.Case is null || !AllowCases.Labels.ContainsKey(rule.Case))
        {
            return $"\"case\" must be one of: {string.Join(", ", AllowCases.Labels.Keys)}.";
        }

        if (string.IsNullOrWhiteSpace(rule.Reason))
        {
            return "\"reason\" must explain why the rule allows the sites.";
        }

        if (rule.Method is null && rule.Category is null && rule.Operand is null && rule.File is null && rule.Line is null && rule.Once is null && rule.Via is null)
        {
            return "a rule needs at least one match field: method, category, operand, file, line, once or via.";
        }

        if (rule.Category is not null && !FindingCategories.CanBeAllowed(rule.Category))
        {
            return $"\"category\" must be one of: {string.Join(", ", FindingCategories.Allowable)}.";
        }

        if (rule.Line is not null && (rule.File is null || rule.Line < 1))
        {
            return "\"line\" needs \"file\", and it must be 1 or more.";
        }

        if (rule.Case == AllowCases.Pin && rule.Category != AllocationCategory.GcHandle)
        {
            return $"case \"{AllowCases.Pin}\" applies only to category \"{AllocationCategory.GcHandle}\". Add that category to the rule.";
        }

        return null;
    }
}

/// <summary>Matches a method's full display name against a rule's method name.</summary>
internal static class MethodNamePattern
{
    private const string MemberSeparator = "::";

    /// <summary>A name with a parameter list must equal the full name. A name without one matches every overload.</summary>
    public static bool Matches(string fullName, string pattern) =>
        pattern.Contains('(', StringComparison.Ordinal) ? fullName == pattern : WithoutParameters(fullName) == pattern;

    private static string WithoutParameters(string fullName)
    {
        int separator = fullName.IndexOf(MemberSeparator, StringComparison.Ordinal);
        int open = fullName.IndexOf('(', Math.Max(separator, 0));
        return open < 0 ? fullName : fullName[..open];
    }
}

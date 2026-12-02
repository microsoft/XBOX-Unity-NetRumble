using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityBuild.Assemblies;

namespace UnityBuild.Planning;

/// <summary>
/// Evaluates asmdef and plug-in "defineConstraints" (Unity Manual, "Assembly Definition Inspector window reference"):
/// every entry must hold; an entry holds when one of its "||" parts holds; "!X" holds when X is not defined.
/// The rules follow UnityEditor.Scripting.ScriptCompilation.DefineConstraintsHelper.
/// </summary>
internal static class DefineConstraints
{
    private static readonly Regex OrSeparator = new(@"\|\|", RegexOptions.CultureInvariant);

    /// <summary>Returns null when every constraint holds. Otherwise returns the first constraint that fails.</summary>
    public static string? FirstUnmet(IReadOnlyList<string> constraints, IReadOnlySet<string> defines)
    {
        foreach (string constraint in constraints)
        {
            if (!Holds(constraint, defines))
            {
                return constraint;
            }
        }
        return null;
    }

    /// <summary>Returns null when every constraint is well formed. Otherwise returns the first bad one.</summary>
    public static string? FirstInvalid(IReadOnlyList<string> constraints)
    {
        foreach (string constraint in constraints)
        {
            if (string.IsNullOrWhiteSpace(constraint))
            {
                return constraint;
            }
            foreach (string part in OrSeparator.Split(constraint))
            {
                string symbol = part.Trim().TrimStart('!');
                if (!AsmdefData.IsDefineSymbol(symbol))
                {
                    return constraint;
                }
            }
        }
        return null;
    }

    private static bool Holds(string constraint, IReadOnlySet<string> defines)
    {
        foreach (string part in OrSeparator.Split(constraint))
        {
            string trimmed = part.Trim();
            bool negated = trimmed.StartsWith('!');
            string symbol = negated ? trimmed[1..] : trimmed;
            if (defines.Contains(symbol) != negated)
            {
                return true;
            }
        }
        return false;
    }
}

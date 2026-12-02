using System;
using System.Collections.Immutable;
using System.Reflection.Metadata;
using IlScan.IL;

namespace IlScan.Analysis;

/// <summary>
/// Detects Roslyn's static-lambda cache around a delegate creation:
/// <c>ldsfld &lt;&gt;9__X; dup; brtrue(.s) L; pop; ...; newobj Delegate::.ctor; dup; stsfld &lt;&gt;9__X; L:</c>.
/// Such a delegate is allocated once and then reused.
/// </summary>
public static class LambdaCachePattern
{
    private const string CacheFieldPrefix = "<>9__";
    private const int MaxLookback = 6;
    private const int LoadAndDupLength = 2;

    public static bool IsCachedDelegateCreation(ImmutableArray<ILInstruction> instructions, int newobjIndex, Func<int, string> fieldNameOfToken)
    {
        int lowerBound = Math.Max(LoadAndDupLength, newobjIndex - MaxLookback);
        for (int i = newobjIndex - 1; i >= lowerBound; i--)
        {
            ILInstruction branch = instructions[i];
            if (!branch.IsConditionalTrueBranch)
            {
                continue;
            }

            ILInstruction dup = instructions[i - 1];
            ILInstruction load = instructions[i - LoadAndDupLength];
            return dup.Code == ILOpCode.Dup
                && load.Code == ILOpCode.Ldsfld
                && fieldNameOfToken(load.Token).StartsWith(CacheFieldPrefix, StringComparison.Ordinal)
                && branch.BranchTarget > instructions[newobjIndex].Offset;
        }

        return false;
    }
}

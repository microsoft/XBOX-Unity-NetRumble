using System.Collections.Immutable;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace IlScan.IL;

/// <summary>One decoded IL instruction. <see cref="Operand"/> holds integers, tokens and variable indexes.</summary>
public readonly record struct ILInstruction(
    int Offset,
    OpCode OpCode,
    long Operand,
    double RealOperand,
    ImmutableArray<int> BranchTargets)
{
    public ILOpCode Code => (ILOpCode)unchecked((ushort)OpCode.Value);

    public int Token => unchecked((int)Operand);

    public EntityHandle TokenHandle => MetadataTokens.EntityHandle(Token);

    public bool IsConditionalTrueBranch => Code is ILOpCode.Brtrue or ILOpCode.Brtrue_s;

    public int BranchTarget => BranchTargets[0];
}

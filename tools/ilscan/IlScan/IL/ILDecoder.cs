using System;
using System.Collections.Immutable;
using System.Reflection.Emit;
using System.Reflection.Metadata;

namespace IlScan.IL;

/// <summary>Decodes a method body's IL byte stream into instructions (all opcodes, operand sizes and switch tables).</summary>
public static class ILDecoder
{
    public static ImmutableArray<ILInstruction> Decode(BlobReader il)
    {
        ImmutableArray<ILInstruction>.Builder instructions = ImmutableArray.CreateBuilder<ILInstruction>();
        while (il.RemainingBytes > 0)
        {
            int offset = il.Offset;
            OpCode opCode = ReadOpCode(ref il);
            instructions.Add(ReadInstruction(ref il, offset, opCode));
        }

        return instructions.ToImmutable();
    }

    private static OpCode ReadOpCode(ref BlobReader il)
    {
        byte first = il.ReadByte();
        return first == OpCodeTable.TwoBytePrefix
            ? OpCodeTable.TwoByteOpCode(il.ReadByte())
            : OpCodeTable.OneByteOpCode(first);
    }

    private static ILInstruction ReadInstruction(ref BlobReader il, int offset, OpCode opCode) => opCode.OperandType switch
    {
        OperandType.InlineNone => Simple(offset, opCode, 0),
        OperandType.ShortInlineBrTarget => Branch(offset, opCode, ReadShortBranch(ref il)),
        OperandType.InlineBrTarget => Branch(offset, opCode, ReadLongBranch(ref il)),
        OperandType.ShortInlineI => Simple(offset, opCode, opCode.Value == OpCodes.Ldc_I4_S.Value ? il.ReadSByte() : il.ReadByte()),
        OperandType.ShortInlineVar => Simple(offset, opCode, il.ReadByte()),
        OperandType.InlineVar => Simple(offset, opCode, il.ReadUInt16()),
        OperandType.InlineI => Simple(offset, opCode, il.ReadInt32()),
        OperandType.InlineI8 => Simple(offset, opCode, il.ReadInt64()),
        OperandType.ShortInlineR => new ILInstruction(offset, opCode, 0, il.ReadSingle(), ImmutableArray<int>.Empty),
        OperandType.InlineR => new ILInstruction(offset, opCode, 0, il.ReadDouble(), ImmutableArray<int>.Empty),
        OperandType.InlineField or OperandType.InlineMethod or OperandType.InlineSig
            or OperandType.InlineString or OperandType.InlineTok or OperandType.InlineType => Simple(offset, opCode, il.ReadInt32()),
        OperandType.InlineSwitch => new ILInstruction(offset, opCode, 0, 0, ReadSwitchTargets(ref il)),
        _ => throw new InvalidOperationException($"Unsupported operand type {opCode.OperandType} for {opCode.Name} at IL_{offset:x4}."),
    };

    private static ILInstruction Simple(int offset, OpCode opCode, long operand) =>
        new(offset, opCode, operand, 0, ImmutableArray<int>.Empty);

    private static ILInstruction Branch(int offset, OpCode opCode, int target) =>
        new(offset, opCode, target, 0, ImmutableArray.Create(target));

    private static int ReadShortBranch(ref BlobReader il)
    {
        sbyte delta = il.ReadSByte();
        return il.Offset + delta;
    }

    private static int ReadLongBranch(ref BlobReader il)
    {
        int delta = il.ReadInt32();
        return il.Offset + delta;
    }

    private static ImmutableArray<int> ReadSwitchTargets(ref BlobReader il)
    {
        uint count = il.ReadUInt32();
        var deltas = new int[count];
        for (int i = 0; i < deltas.Length; i++)
        {
            deltas[i] = il.ReadInt32();
        }

        int nextInstruction = il.Offset;
        ImmutableArray<int>.Builder targets = ImmutableArray.CreateBuilder<int>(deltas.Length);
        foreach (int delta in deltas)
        {
            targets.Add(nextInstruction + delta);
        }

        return targets.MoveToImmutable();
    }
}

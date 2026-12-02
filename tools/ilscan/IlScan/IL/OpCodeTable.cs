using System;
using System.Reflection;
using System.Reflection.Emit;

namespace IlScan.IL;

/// <summary>
/// Every ECMA-335 opcode (one- and two-byte) with its operand kind, built from
/// <see cref="OpCodes"/> so no opcode is hand-typed.
/// </summary>
public static class OpCodeTable
{
    public const byte TwoBytePrefix = 0xFE;
    private const int ByteRange = 256;
    private const int HighByteShift = 8;
    private const int LowByteMask = 0xFF;

    private static readonly OpCode?[] OneByte = new OpCode?[ByteRange];
    private static readonly OpCode?[] TwoByte = new OpCode?[ByteRange];

    static OpCodeTable()
    {
        foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.GetValue(null) is not OpCode opCode || opCode.OpCodeType == OpCodeType.Nternal)
            {
                continue;
            }

            Register(opCode);
        }
    }

    public static OpCode OneByteOpCode(byte value) =>
        OneByte[value] ?? throw new InvalidOperationException($"Undefined one-byte opcode 0x{value:X2}.");

    public static OpCode TwoByteOpCode(byte value) =>
        TwoByte[value] ?? throw new InvalidOperationException($"Undefined two-byte opcode 0xFE 0x{value:X2}.");

    private static void Register(OpCode opCode)
    {
        ushort value = unchecked((ushort)opCode.Value);
        if (opCode.Size == 1)
        {
            OneByte[value & LowByteMask] = opCode;
        }
        else if ((value >> HighByteShift) == TwoBytePrefix)
        {
            TwoByte[value & LowByteMask] = opCode;
        }
    }
}

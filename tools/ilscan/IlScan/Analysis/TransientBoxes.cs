using System.Reflection.Metadata;
using IlScan.IL;

namespace IlScan.Analysis;

/// <summary>
/// Finds a <c>box</c> whose result the next instruction only tests for null (<c>brtrue</c>, <c>brfalse</c>) or unboxes
/// again (<c>unbox.any</c>, <c>unbox</c>). The boxed object never escapes, so a compiler can drop the box. C# emits these
/// patterns for <c>value == null</c> and <c>(T)(object)value</c> in generic code. IL2CPP can still keep them.
/// </summary>
public static class TransientBoxes
{
    public static bool IsTransient(DecodedMethod method, int index)
    {
        if (method.Instructions[index].Code != ILOpCode.Box || index + 1 >= method.Instructions.Length)
        {
            return false;
        }

        ILInstruction next = method.Instructions[index + 1];
        return next.Code is ILOpCode.Brtrue or ILOpCode.Brtrue_s or ILOpCode.Brfalse or ILOpCode.Brfalse_s or ILOpCode.Unbox_any or ILOpCode.Unbox;
    }
}

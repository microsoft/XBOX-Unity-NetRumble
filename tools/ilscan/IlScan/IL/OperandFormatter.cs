using System.Globalization;
using System.Linq;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Text;
using IlScan.Analysis;
using IlScan.Metadata;

namespace IlScan.IL;

/// <summary>Renders an instruction operand for IL listings (tokens resolved to names, branch targets as labels).</summary>
public sealed class OperandFormatter
{
    private const int UserStringOffsetMask = 0x00FFFFFF;
    private const char EscapeCharacter = '\\';
    private const int FirstPrintable = 0x20;

    private readonly MemberResolver _members;

    public OperandFormatter(MemberResolver members) => _members = members;

    public static string Label(int offset) => "IL_" + offset.ToString("x4", CultureInfo.InvariantCulture);

    public string Format(DecodedMethod method, ILInstruction instruction) => instruction.OpCode.OperandType switch
    {
        OperandType.InlineNone => string.Empty,
        OperandType.ShortInlineBrTarget or OperandType.InlineBrTarget => Label(instruction.BranchTarget),
        OperandType.InlineSwitch => "(" + string.Join(", ", instruction.BranchTargets.Select(Label)) + ")",
        OperandType.ShortInlineR or OperandType.InlineR => instruction.RealOperand.ToString("R", CultureInfo.InvariantCulture),
        OperandType.InlineString => Quote(method.Module.Reader.GetUserString(MetadataTokens.UserStringHandle(instruction.Token & UserStringOffsetMask))),
        OperandType.InlineMethod => MethodDisplay.Format(_members.ResolveMethod(method.Module, instruction.TokenHandle, method.Generics), NameStyle.Full),
        OperandType.InlineField => FormatField(method, instruction.TokenHandle),
        OperandType.InlineType => TypeNameFormatter.Format(method.Module.Shapes.FromTypeHandle(instruction.TokenHandle, method.Generics), NameStyle.Full),
        OperandType.InlineTok => FormatToken(method, instruction.TokenHandle),
        OperandType.InlineSig => "signature 0x" + instruction.Token.ToString("X8", CultureInfo.InvariantCulture),
        _ => instruction.Operand.ToString(CultureInfo.InvariantCulture),
    };

    private string FormatField(DecodedMethod method, EntityHandle handle)
    {
        FieldTarget field = _members.ResolveField(method.Module, handle, method.Generics);
        return TypeNameFormatter.Format(field.DeclaringType, NameStyle.Full) + "::" + field.Name;
    }

    private string FormatToken(DecodedMethod method, EntityHandle handle) => handle.Kind switch
    {
        HandleKind.MethodDefinition or HandleKind.MethodSpecification => MethodDisplay.Format(_members.ResolveMethod(method.Module, handle, method.Generics), NameStyle.Full),
        HandleKind.FieldDefinition => FormatField(method, handle),
        HandleKind.MemberReference => method.Module.Reader.GetMemberReference((MemberReferenceHandle)handle).GetKind() == MemberReferenceKind.Field
            ? FormatField(method, handle)
            : MethodDisplay.Format(_members.ResolveMethod(method.Module, handle, method.Generics), NameStyle.Full),
        _ => TypeNameFormatter.Format(method.Module.Shapes.FromTypeHandle(handle, method.Generics), NameStyle.Full),
    };

    private static string Quote(string text)
    {
        var builder = new StringBuilder(text.Length + 2);
        builder.Append('"');
        foreach (char c in text)
        {
            builder.Append(c switch
            {
                '"' => "\\\"",
                EscapeCharacter => "\\\\",
                '\r' => "\\r",
                '\n' => "\\n",
                '\t' => "\\t",
                _ when c < FirstPrintable => "\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture),
                _ => c.ToString(),
            });
        }

        return builder.Append('"').ToString();
    }
}

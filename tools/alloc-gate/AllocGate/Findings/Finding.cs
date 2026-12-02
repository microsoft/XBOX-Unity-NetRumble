using System.Collections.Generic;
using IlScan.Debugging;
using IlScan.Metadata;
using IlScan.Text;

namespace AllocGate.Findings;

/// <summary>Where the code of a finding lives.</summary>
internal enum FindingOrigin
{
    /// <summary>A scanned assembly (the PlayFab adapter; the SDK in the demonstration).</summary>
    Scanned,

    /// <summary>The class library that IL2CPP compiles (mscorlib, System, System.Core and the other assemblies).</summary>
    ClassLibrary,
}

/// <summary>
/// One thing that the gate judges, at one IL instruction of a method that a hot path reaches: an allocation site, or a
/// call to a P/Invoke declaration that needs marshaling (category "marshaling", with the problems listed). A method
/// marked [HotPath] that has no IL body is a finding too (category "extern-entry-point"); it is about the method's
/// declaration, not about an instruction. A call into the C# code of an SDK assembly is not a finding: it is an
/// <see cref="SdkCall"/>, which the gate lists and does not judge.
/// </summary>
internal sealed record Finding(
    FindingOrigin Origin,
    MethodDefinitionRef Method,
    string MethodName,
    int ILOffset,
    string OpCode,
    string Category,
    string Operand,
    string Note,
    string OnceReason,
    SourceLocation? Location,
    bool ExceptionPath,
    bool TransientBox,
    IReadOnlyList<string> Problems)
{
    public bool Once => OnceReason.Length > 0;

    /// <summary>False for a finding about a method's declaration. Such a finding has no IL instruction and no IL offset.</summary>
    public bool AtInstruction => OpCode.Length > 0;

    /// <summary>The source file relative to the source root, with forward slashes; empty when the code has no PDB.</summary>
    public string File => SourcePath.File(Location);

    public int Line => SourcePath.Line(Location);
}

/// <summary>A P/Invoke call that needs no marshaling but sets SetLastError. It is reported, and it does not fail the gate.</summary>
internal sealed record SetLastErrorCall(MethodDefinitionRef Caller, string CallerName, int ILOffset, string Target, SourceLocation? Location);

/// <summary>
/// A call from a scanned method that a hot path reaches into the C# code of an SDK assembly.
/// The gate does not scan the SDK, so it lists the call and does not judge it. A separate measurement covers the SDK's
/// garbage. A call in a static constructor runs once (OnceReason).
/// </summary>
internal sealed record SdkCall(
    MethodDefinitionRef Caller,
    string CallerName,
    int ILOffset,
    string OpCode,
    string SdkAssembly,
    string SdkMethod,
    SourceLocation? Location,
    bool ExceptionPath,
    string OnceReason)
{
    public bool Once => OnceReason.Length > 0;

    /// <summary>The source file relative to the source root, with forward slashes; empty when the line is not known.</summary>
    public string File => SourcePath.File(Location);

    public int Line => SourcePath.Line(Location);
}

/// <summary>The file and line of a source location as the reports write them.</summary>
internal static class SourcePath
{
    public static string File(SourceLocation? location) => location is SourceLocation known ? Markdown.RepoPath(known.DocumentPath) : string.Empty;

    public static int Line(SourceLocation? location) => location?.Line ?? 0;
}

/// <summary>One P/Invoke declaration of a scanned assembly, whether or not a hot path calls it.</summary>
internal sealed record PInvokeDeclaration(string Assembly, string Method, bool IsPublic, IReadOnlyList<string> Problems, bool SetLastError);

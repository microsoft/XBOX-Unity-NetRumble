using System.Collections.Generic;

namespace IlScan.Config;

/// <summary>
/// Selects methods of the scanned assemblies. Type is the metadata name (nested types use '/').
/// Method "*" selects all methods. RequiresDefine skips the selector when the symbol is not compiled in.
/// </summary>
public sealed record MethodSelector(
    string Type,
    string Method,
    bool? IsStatic,
    string? Visibility,
    IReadOnlyList<string>? Exclude,
    string? RequiresDefine,
    string? Purpose);

/// <summary>
/// A call to the generic method Type::Method&lt;...&gt; reaches every instance constructor of its type argument
/// at TypeArgumentIndex (used for reflection-based object pools).
/// </summary>
public sealed record ReflectionEdgeRule(string Type, string Method, int TypeArgumentIndex, string Reason);

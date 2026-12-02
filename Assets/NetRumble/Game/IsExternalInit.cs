#nullable enable

namespace System.Runtime.CompilerServices
{
    /// <summary>
    /// Lets C# 9 compile <c>init</c> accessors. .NET Standard 2.1 lacks this type, and the
    /// copy in <c>NetRumble.Core</c> is internal to that assembly.
    /// </summary>
    internal static class IsExternalInit
    {
    }
}

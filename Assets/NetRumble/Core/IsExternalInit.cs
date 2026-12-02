#nullable enable

namespace System.Runtime.CompilerServices
{
    /// <summary>
    /// Lets C# 9 compile <c>init</c> accessors and records. .NET Standard 2.1 lacks this type.
    /// </summary>
    internal static class IsExternalInit
    {
    }
}

// Words the result of a failed the PlayFab adapter call for the log.
#nullable enable

using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>Words the result of a failed the PlayFab adapter call for the log.</summary>
    /// <remarks>
    /// A result of the PlayFab adapter holds a code and an HRESULT,
    /// never an ID, a name or a token, so the text is safe for the log.
    /// </remarks>
    internal static class KitCallText
    {
        /// <summary>The call, the code that the PlayFab adapter returned, and the HRESULT in hexadecimal
        /// form.</summary>
        public static string Describe(string call, KitResult result)
            => $"{call} returned {result.Code} with HRESULT 0x{result.HResult:X8}.";
    }
}

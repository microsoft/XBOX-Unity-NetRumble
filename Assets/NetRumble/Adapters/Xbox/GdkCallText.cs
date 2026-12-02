// Words the result of a failed GDK call for the log.
#nullable enable

namespace NetRumble.Adapters.Xbox
{
    /// <summary>Words the result of a failed GDK call for the log.</summary>
    internal static class GdkCallText
    {
        /// <summary>The call and the HRESULT that it returned, in the GDK's hexadecimal form.</summary>
        public static string Describe(string call, int result) => $"{call} returned HRESULT 0x{result:X8}.";
    }
}

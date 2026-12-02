// The end of a Windows player's own process at once, with TerminateProcess: the IProcessEnd adapter of KeptRuntimeExit.
#nullable enable

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using NetRumble.Platform;

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// Ends the process of a Windows player at once, with <c>TerminateProcess</c> on the process itself.
    /// </summary>
    /// <remarks>
    /// When it works, Windows ends every thread of the process, also the thread that called it.
    /// No later code of Unity, of the IL2CPP runtime or of a native library runs,
    /// and no native library gets the notice of the end of the process (<c>DLL_PROCESS_DETACH</c>).
    /// Windows closes the handles, the sockets and the memory of the process. A PC player with "Build for
    /// Microsoft GDK" is a Windows player, so this adapter sits with the other adapters of the GDK's PC platform.
    /// </remarks>
    public sealed class WindowsProcessEnd : IProcessEnd
    {
        /// <inheritdoc/>
        public void EndNow(int exitCode)
        {
            if (!TerminateProcess(GetCurrentProcess(), unchecked((uint)exitCode)))
            {
                throw new InvalidOperationException(
                    $"NetRumble end: Windows did not end the process. TerminateProcess failed with the error {Marshal.GetLastWin32Error()}.");
            }
        }

        // A pseudo handle of the process itself, which needs no close.
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool TerminateProcess(IntPtr process, uint exitCode);
    }
}
#endif
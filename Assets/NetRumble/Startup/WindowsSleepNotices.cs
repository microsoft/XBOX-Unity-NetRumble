// The registration for Windows' sleep and wake notices in Windows players: each goes to the main thread's queue.
#nullable enable

using System;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System.Runtime.InteropServices;
using AOT;
#endif

namespace NetRumble.Startup
{
    /// <summary>The state of the registration for Windows' notices of sleep and wake.</summary>
    /// <remarks>Zero is not a state, so an unset value never reads as one.</remarks>
    internal enum SleepNoticesState
    {
        /// <summary>Windows sends the notices to the game.</summary>
        Registered = 1,

        /// <summary>
        /// The Editor registers nothing: a reload of its scripts could leave Windows a callback that no longer exists.
        /// </summary>
        Editor,

        /// <summary>
        /// The player does not run on Windows.
        /// A console player makes no such registration: its own events come from Unity.
        /// </summary>
        NotWindows,

        /// <summary>Windows refused the registration, with <see cref="WindowsSleepNotices.Code"/>.</summary>
        Refused,

        /// <summary>This Windows has no such registration.</summary>
        Unsupported,
    }

    /// <summary>
    /// Registers for Windows' notices that the PC goes to Sleep or to Hibernate and that it wakes,
    /// and posts each notice to the queue for the main thread (<see cref="SleepNoticeQueue"/>).
    /// Unity, Unity's GDK package and the PlayFab adapter give no such event on PC,
    /// and the game must still end its online play and keep its offline play across a Sleep.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It uses <c>RegisterSuspendResumeNotification</c> with a callback (Windows 8 and later, desktop apps),
    /// so it needs no window of its own and does not touch Unity's window. Windows calls the callback on
    /// a thread that it chooses. The callback only posts the notice, and after a sleep notice it waits,
    /// at most 1.5 s, until the main thread has run the steps of the suspend. It calls no Unity function,
    /// except to log an exception, because an exception must never leave a callback of Windows.
    /// </para>
    /// <para>
    /// Only Windows players register. The callback's context is a handle of the queue,
    /// so no static field holds the queue. The end of the game unregisters, and the process keeps the context
    /// and the callback's parameters until it ends, so a callback that runs at that moment still finds them.
    /// </para>
    /// </remarks>
    internal sealed class WindowsSleepNotices : IDisposable
    {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        // DEVICE_NOTIFY_CALLBACK: the recipient is the callback's parameters, not a window.
        private const uint DeviceNotifyCallback = 2;

        // The power events of Windows (WinUser.h): the sleep, the wake with a person, and every wake.
        private const uint PowerEventSuspend = 4;
        private const uint PowerEventResumeByUser = 7;
        private const uint PowerEventResumeAutomatic = 18;

        // The delegate of the static callback, kept for as long as the process may call it.
        private static readonly NoticeCallback Callback = OnNotice;

        private IntPtr _handle;

        /// <param name="queue">The queue that takes each notice.</param>
        public WindowsSleepNotices(SleepNoticeQueue queue)
        {
            if (queue is null)
            {
                throw new ArgumentNullException(nameof(queue));
            }

            var context = GCHandle.Alloc(queue);
            var parameters = Marshal.AllocHGlobal(Marshal.SizeOf<SubscribeParameters>());
            Marshal.StructureToPtr(
                new SubscribeParameters
                {
                    Callback = Marshal.GetFunctionPointerForDelegate(Callback),
                    Context = GCHandle.ToIntPtr(context)
                },
                parameters,
                false);

            try
            {
                _handle = RegisterSuspendResumeNotification(parameters, DeviceNotifyCallback);
            }
            catch (EntryPointNotFoundException)
            {
                State = SleepNoticesState.Unsupported;
            }

            if (_handle != IntPtr.Zero)
            {
                State = SleepNoticesState.Registered;
                return;
            }

            if (State != SleepNoticesState.Unsupported)
            {
                State = SleepNoticesState.Refused;
                Code = HresultOf(Marshal.GetLastWin32Error());
            }

            // Windows holds nothing of a refused registration, so its memory goes now.
            context.Free();
            Marshal.FreeHGlobal(parameters);
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate uint NoticeCallback(IntPtr context, uint type, IntPtr setting);
#else
        /// <param name="queue">The queue that would take each notice.</param>
        public WindowsSleepNotices(SleepNoticeQueue queue)
        {
            if (queue is null)
            {
                throw new ArgumentNullException(nameof(queue));
            }

#if UNITY_EDITOR
            State = SleepNoticesState.Editor;
#else
            State = SleepNoticesState.NotWindows;
#endif
        }
#endif

        /// <summary>The state of the registration.</summary>
        public SleepNoticesState State { get; }

        /// <summary>The HRESULT of a refused registration, or 0.</summary>
        public int Code { get; }

        /// <summary>Unregisters, at the end of the game. Windows sends no notice after it.</summary>
        public void Dispose()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (_handle == IntPtr.Zero)
            {
                return;
            }

            if (!UnregisterSuspendResumeNotification(_handle))
            {
                UnityEngine.Debug.LogWarning(
                    $"NetRumble lifecycle: Windows did not take back the registration for its sleep notices, with the code 0x{HresultOf(Marshal.GetLastWin32Error()):X8}. The game ends anyway.");
            }

            _handle = IntPtr.Zero;
#endif
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        /// <summary>
        /// Windows' callback: it posts the notice, and returns 0, the code of success. It never throws.
        /// </summary>
        [MonoPInvokeCallback(typeof(NoticeCallback))]
        private static uint OnNotice(IntPtr context, uint type, IntPtr setting)
        {
            try
            {
                if (GCHandle.FromIntPtr(context).Target is SleepNoticeQueue queue && NoticeOf(type) is { } notice)
                {
                    queue.Post(notice, SleepNoticeSource.Windows);
                }
            }
            catch (Exception failure)
            {
                // Unity takes a log line from any thread.
                // The exception goes no further, because it must not leave the callback.
                UnityEngine.Debug.LogException(failure);
            }

            return 0;
        }

        private static SleepNotice? NoticeOf(uint type) => type switch
        {
            PowerEventSuspend => SleepNotice.Sleep,
            PowerEventResumeAutomatic => SleepNotice.WakeAutomatic,
            PowerEventResumeByUser => SleepNotice.WakeByUser,
            _ => null,
        };

        /// <summary>HRESULT_FROM_WIN32: the HRESULT of a Windows error code.</summary>
        private static int HresultOf(int error) => error <= 0 ? error : (int)(((uint)error & 0x0000FFFF) | 0x80070000);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr RegisterSuspendResumeNotification(IntPtr recipient, uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnregisterSuspendResumeNotification(IntPtr handle);

        /// <summary>DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS: the callback and its context.</summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct SubscribeParameters
        {
            public IntPtr Callback;
            public IntPtr Context;
        }
#endif
    }
}

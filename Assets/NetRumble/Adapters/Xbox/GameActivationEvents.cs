// The game's own binding to the GDK's activation event (XGameActivation.h), which Unity's GDK package does not wrap.
// Ported from Godot NetRumble's GDK add-on, xbox_activation.cpp,
// and MonoGame NetRumble GameCoreActivityService.cs.
#nullable enable

#if MICROSOFT_GDK_SUPPORT
using System;
using System.Runtime.InteropServices;
using System.Text;
using AOT;
using Gdk = global::Unity.XGamingRuntime;

namespace NetRumble.Adapters.Xbox
{
    /// <summary>The kind of a GDK activation (<c>XGameActivationType</c>), with the GDK's numbers.</summary>
    /// <remarks>
    /// A later GDK can add kinds. The game reads these four, and it ignores any other kind, as the GDK asks.
    /// </remarks>
    internal enum GameActivationKind : uint
    {
        /// <summary>The platform started the game, or brought it to the front, with a protocol address.</summary>
        Protocol = 0,

        /// <summary>A file of the game's file type started the game. NetRumble has no file type.</summary>
        File = 1,

        /// <summary>The game received an invitation that the player has not accepted yet.</summary>
        PendingGameInvite = 2,

        /// <summary>The player accepted an invitation.</summary>
        AcceptedGameInvite = 3,
    }

    /// <summary>
    /// One registration of the game for the activation event of the GDK (<c>XGameActivationRegisterForEvent</c>),
    /// and the accept of a pending invitation (<c>XGameActivationAcceptPendingInvite</c>).
    /// Unity's GDK package 1.7.0 wraps neither, so the game binds the three functions
    /// of the event itself, from the library that the package loads for its own calls.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The callback.</b> The registration uses the process task queue,
    /// so the GDK calls back on a thread of the pool. The callback is static and marked for IL2CPP.
    /// It reads the kind and the address of an activation of the four kinds that it knows,
    /// and gives both to the receiver at once. It calls no GDK function, and no exception leaves it.
    /// </para>
    /// <para>
    /// <b>The address.</b> The GDK gives a UTF-8 text that is valid only while the callback runs, so the callback
    /// copies it. No text, and a text of more than <see cref="MaxAddressBytes"/> bytes, give an empty address.
    /// An address holds a way into a match and IDs that name players, so the binding never writes it.
    /// </para>
    /// <para>
    /// <b>The end.</b> <see cref="Unregister"/> ends the registration with a wait, so no callback runs after it,
    /// and only then frees the handle of the receiver. When the player's GDK library lacks the functions,
    /// as a library from before the GDK of April 2026 does, each call throws <see cref="DllNotFoundException"/>
    /// or <see cref="EntryPointNotFoundException"/>, and the caller decides what follows.
    /// </para>
    /// </remarks>
    internal sealed class GameActivationEvents
    {
        // Far more than the longest address that the platform gives: a connection string of less than 512 characters,
        // percent-encoded, with the IDs of two players. A longer text has no end that the callback can trust.
        private const int MaxAddressBytes = 8192;

        // The delegate of the static callback, kept for as long as the process may call it.
        private static readonly ActivationCallback Callback = OnActivation;

        private readonly ulong _token;
        private GCHandle _receiver;

        private GameActivationEvents(ulong token, GCHandle receiver)
        {
            _token = token;
            _receiver = receiver;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void ActivationCallback(IntPtr context, IntPtr activationInfo);

        /// <summary>
        /// Registers <paramref name="receive"/> for the activation event, on the process task queue. It gets the
        /// kind and the address of each activation, on a thread of the pool, until <see cref="Unregister"/>.
        /// </summary>
        /// <param name="receive">Takes each activation. It must not wait for the main thread.</param>
        /// <param name="registration">The registration when the GDK took it, else null.</param>
        /// <returns>The HRESULT of the registration.</returns>
        /// <exception cref="DllNotFoundException">The player has no GDK runtime library.</exception>
        /// <exception cref="EntryPointNotFoundException">The player's
        /// GDK runtime library has no activation event.</exception>
        public static int Register(Action<GameActivationKind, string> receive, out GameActivationEvents? registration)
        {
            if (receive is null)
            {
                throw new ArgumentNullException(nameof(receive));
            }

            var receiver = GCHandle.Alloc(receive);
            registration = null;
            int result;
            ulong token;

            try
            {
                result = XGameActivationRegisterForEvent(IntPtr.Zero, GCHandle.ToIntPtr(receiver), Callback, out token);
            }
            catch
            {
                // A missing library or function registers nothing, so the handle goes now.
                receiver.Free();
                throw;
            }

            if (Gdk.HR.SUCCEEDED(result))
            {
                registration = new GameActivationEvents(token, receiver);
                return result;
            }

            // The GDK keeps nothing of a refused registration, so the handle goes now.
            receiver.Free();
            return result;
        }

        /// <summary>
        /// Accepts one pending invitation, by its address. The platform then gives the invitation again, as an accepted
        /// invitation, through the same event. Call it on the main thread, never inside a callback.
        /// </summary>
        /// <returns>The HRESULT of the accept.</returns>
        /// <exception cref="DllNotFoundException">The player has no GDK runtime library.</exception>
        /// <exception cref="EntryPointNotFoundException">The player's GDK
        /// runtime library cannot accept a pending invitation.</exception>
        public int AcceptPendingInvite(string address)
        {
            if (address is null)
            {
                throw new ArgumentNullException(nameof(address));
            }

            // The function reads a UTF-8 text that ends with a zero byte, which the last byte of the array is.
            var text = new byte[Encoding.UTF8.GetByteCount(address) + 1];
            Encoding.UTF8.GetBytes(address, 0, address.Length, text, 0);
            return XGameActivationAcceptPendingInvite(text);
        }

        /// <summary>
        /// Ends the registration. The call waits while a callback runs, so no callback comes after it,
        /// and then the handle of the receiver goes. A second call does nothing. Never call it inside a callback.
        /// </summary>
        public void Unregister()
        {
            if (!_receiver.IsAllocated)
            {
                return;
            }

            // With the wait, the call ends only after each callback that runs, and it then always returns true.
            _ = XGameActivationUnregisterForEvent(_token, true);
            var receiver = _receiver;
            _receiver = default;
            receiver.Free();
        }

        /// <summary>
        /// The GDK's callback: it gives the kind and a copy of the address to the receiver. It never throws.
        /// </summary>
        [MonoPInvokeCallback(typeof(ActivationCallback))]
        private static void OnActivation(IntPtr context, IntPtr activationInfo)
        {
            try
            {
                if (context == IntPtr.Zero
                    || activationInfo == IntPtr.Zero
                    || GCHandle.FromIntPtr(context).Target is not Action<GameActivationKind, string> receive)
                {
                    return;
                }

                // XGameActivationInfo holds the kind, a 32-bit number, and then a text,
                // at the alignment of a pointer. Each kind of the GDK of April 2026 has that text;
                // the game reads nothing of a later kind, as the GDK asks.
                var kind = (GameActivationKind)(uint)Marshal.ReadInt32(activationInfo);

                if (kind > GameActivationKind.AcceptedGameInvite)
                {
                    return;
                }

                receive(kind, ReadAddress(Marshal.ReadIntPtr(activationInfo, IntPtr.Size)));
            }
            catch (Exception failure)
            {
                // An exception must not return into native code. Unity takes a log line from any thread, and no text of
                // this binding holds an address.
                UnityEngine.Debug.LogException(failure);
            }
        }

        // Copies a native UTF-8 text that ends with a zero byte.
        // No text, and a text longer than the limit, give an empty address.
        private static string ReadAddress(IntPtr text)
        {
            if (text == IntPtr.Zero)
            {
                return string.Empty;
            }

            var length = 0;

            while (Marshal.ReadByte(text, length) != 0)
            {
                if (++length > MaxAddressBytes)
                {
                    return string.Empty;
                }
            }

            var bytes = new byte[length];
            Marshal.Copy(text, bytes, 0, length);
            return Encoding.UTF8.GetString(bytes);
        }

        [DllImport(Gdk.Interop.XGamingRuntimeInterop.ThunkDllName, CallingConvention = CallingConvention.StdCall)]
        private static extern int XGameActivationRegisterForEvent(
            IntPtr queue,
            IntPtr context,
            ActivationCallback callback,
            out ulong token);

        [DllImport(Gdk.Interop.XGamingRuntimeInterop.ThunkDllName, CallingConvention = CallingConvention.StdCall)]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool XGameActivationUnregisterForEvent(
            ulong token,
            [MarshalAs(UnmanagedType.I1)] bool wait);

        [DllImport(Gdk.Interop.XGamingRuntimeInterop.ThunkDllName, CallingConvention = CallingConvention.StdCall)]
        private static extern int XGameActivationAcceptPendingInvite(byte[] inviteUri);
    }
}
#endif

// Checks one text of a player with the string verification of XBOX services, one check at a time, for the chat.
// Ported from Godot NetRumble moderation_service.gd.
#nullable enable

using System;
using NetRumble.Platform;
#if MICROSOFT_GDK_SUPPORT
using Gdk = global::Unity.XGamingRuntime;
#endif

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// Checks one text of a player, as the XBOX rules for player text ask, with the string
    /// verification of XBOX services (<c>XblStringVerifyStringAsync</c>), one check at a time.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The steps.</b> <see cref="Start"/> starts a check with the services context of
    /// <see cref="XboxServicesHost"/>. The answer comes through the GDK task queue: read
    /// <see cref="IsFinished"/> once a frame, then <see cref="ReadAnswer"/>, then call
    /// <see cref="Release"/>. <see cref="Release"/> also drops a check that the caller no longer
    /// waits for; its callback still runs later and changes nothing.
    /// </para>
    /// <para>
    /// <b>Fail closed.</b> The caller sends or shows a text only when the service answered that the
    /// text is acceptable. A text that the service finds offensive or too long is refused. A check
    /// that cannot start, a call that failed, and an unknown error of the service give no answer.
    /// </para>
    /// <para>
    /// The host of the Gaming Runtime and <see cref="XboxServicesHost"/> each keep a record of a check
    /// until its callback has run, so neither the runtime nor XBOX services stop under it. The text
    /// comes from a player: the class never writes it, or the part that the service quotes, to a log.
    /// Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class XboxStringVerifier
    {
        private readonly GamingRuntimeHost _runtime;
        private readonly XboxServicesHost _services;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private Check? _check;

        /// <param name="runtime">The host of the Gaming Runtime, whose queue runs the callback of a check.</param>
        /// <param name="services">The game's XBOX services, which give the services context.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public XboxStringVerifier(GamingRuntimeHost runtime, XboxServicesHost services)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            _services = services ?? throw new ArgumentNullException(nameof(services));
        }

        /// <summary>True when the running check has an answer. False when no check runs.</summary>
        public bool IsFinished => _check is { HasAnswer: true };

        /// <summary>
        /// Starts a check of <paramref name="text"/>. One check runs at a time, so release the last
        /// one first.
        /// </summary>
        /// <returns>
        /// Ok when the check started. A failure when it cannot start: XBOX services do not run, no
        /// XBOX user is there, the context cannot be made, or a check runs already. After a failure,
        /// no check runs, and the caller neither sends nor shows the text.
        /// </returns>
        public PlatformResult Start(string text)
        {
            _thread.Verify();

            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (_check is not null)
            {
                return PlatformResult.Fail(PlatformStatus.Failed, "A text check runs already.");
            }

#if MICROSOFT_GDK_SUPPORT
            if (!_runtime.IsRunning)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "The Xbox Gaming Runtime does not run, so no text check can start.");
            }

            var context = _services.TryGetContext(out var handle);

            if (context.Failed)
            {
                return context;
            }

            if (handle is null)
            {
                return PlatformResult.Fail(PlatformStatus.Failed, "XBOX services gave no services context.");
            }

            var check = new Check(_runtime.BeginCall(), _services);
            _check = check;
            _services.BeginCall();

            // When the check cannot start, Unity's GDK package calls back at once with the failure.
            Gdk.SDK.XBL.XblStringVerifyStringAsync(handle, text, check.Receive);
            return PlatformResult.Ok();
#else
            return PlatformResult.Fail(
                PlatformStatus.Unavailable,
                "This build was made without Unity's GDK support (MICROSOFT_GDK_SUPPORT).");
#endif
        }

        /// <summary>
        /// Reads the answer of the finished check. It changes nothing.
        /// </summary>
        /// <param name="acceptable">True when the service answered that the text may be sent and shown.</param>
        /// <returns>
        /// Ok when the service answered; <paramref name="acceptable"/> then says how. A failure when the
        /// check gave no answer, or when no finished check is there.
        /// </returns>
        public PlatformResult ReadAnswer(out bool acceptable)
        {
            _thread.Verify();

            if (_check is not { HasAnswer: true } check)
            {
                acceptable = false;
                return PlatformResult.Fail(PlatformStatus.Failed, "No text check has an answer.");
            }

            acceptable = check.Acceptable;
            return check.Outcome;
        }

        /// <summary>
        /// Ends the check, so that the next one can start. A check that has not finished goes on in
        /// XBOX services, and its answer is dropped. Does nothing while no check runs.
        /// </summary>
        public void Release()
        {
            _thread.Verify();
            _check?.Drop();
            _check = null;
        }

        /// <summary>
        /// One check: its answer, and the two records that it keeps until its callback has run.
        /// The GDK calls <see cref="Receive"/> on the main thread, in the host's dispatch,
        /// or inside the call when the check cannot start. The call returns into native code, so it must not throw.
        /// </summary>
        private sealed class Check
        {
            private readonly GdkCall _record;
            private readonly XboxServicesHost _services;
#if MICROSOFT_GDK_SUPPORT
            private bool _dropped;
#endif

            public Check(GdkCall record, XboxServicesHost services)
            {
                _record = record;
                _services = services;
            }

            public bool HasAnswer { get; private set; }

            public bool Acceptable { get; private set; }

            public PlatformResult Outcome { get; private set; }

#if MICROSOFT_GDK_SUPPORT
            /// <summary>The callback of the check. It keeps the answer unless the caller dropped the check.</summary>
            public void Receive(int hresult, Gdk.XblVerifyStringResult? result)
            {
                if (!_dropped)
                {
                    Keep(hresult, result);
                }

                _services.EndCall();

                // Last: nothing of the check is left open that nobody owns.
                _record.End();
            }

            private void Keep(int hresult, Gdk.XblVerifyStringResult? result)
            {
                HasAnswer = true;

                if (Gdk.HR.FAILED(hresult) || result is null)
                {
                    Outcome = PlatformResult.Fail(
                        PlatformStatus.Failed,
                        GdkCallText.Describe("XblStringVerifyStringAsync", hresult));
                    return;
                }

                switch (result.ResultCode)
                {
                    case Gdk.XblVerifyStringResultCode.Success:
                        Acceptable = true;
                        Outcome = PlatformResult.Ok();
                        return;

                    // The service judged the text: it is offensive, or too long to judge.
                    // The part that the service quotes is a player's text, so it never leaves this method.
                    case Gdk.XblVerifyStringResultCode.Offensive:
                    case Gdk.XblVerifyStringResultCode.TooLong:
                        Outcome = PlatformResult.Ok();
                        return;

                    default:
                        Outcome = PlatformResult.Fail(
                            PlatformStatus.Failed,
                            "XBOX services could not verify the text: " + result.ResultCode + ".");
                        return;
                }
            }
#endif

            /// <summary>The caller no longer waits for the answer.</summary>
            public void Drop()
            {
#if MICROSOFT_GDK_SUPPORT
                _dropped = true;
#endif
            }
        }
    }
}

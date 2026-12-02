// Opens the system's profile card of another player through Unity's GDK package, for View Profile.
// Ported from Godot NetRumble moderation_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform;
using NetRumble.Platform.Social;
#if MICROSOFT_GDK_SUPPORT
using Gdk = global::Unity.XGamingRuntime;
#endif

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// Opens the system's profile card of another player for the XBOX user of the game
    /// (<c>XGameUiShowPlayerProfileCardAsync</c>), the one entry point of View Profile.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The steps.</b> <see cref="Show"/> notes a card, and the next <see cref="Update"/> opens it on the task
    /// queue of <see cref="GamingRuntimeHost"/>. The card is the system's window, and the player closes it,
    /// so a card has no deadline, and the game waits for nothing. <see cref="Ended"/> gives the start-up the
    /// end of each card, for its outcome line and its notice of a copy that is not registered:
    /// the answer of the GDK's call, or why the card could not open.
    /// </para>
    /// <para>
    /// The host of the Gaming Runtime keeps a record of each card until its callback has run,
    /// so the runtime does not stop under it. An Xbox ID names a player: the class never writes it to a log,
    /// and <see cref="Ended"/> does not hold it. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class XboxProfileCards : IProfileCards
    {
        private readonly GamingRuntimeHost _runtime;
        private readonly XboxUsers _users;
        private readonly IMonotonicClock _clock;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();

        // Every card from its request until its callback has run.
        private readonly List<Card> _cards = new List<Card>();

        // The cards that this update ended, in the order of their requests. Reused, so an update allocates nothing.
        private readonly List<Card> _ended = new List<Card>();
        private readonly Predicate<Card> _hasEnded = card => card.HasEnded;

        /// <param name="runtime">The host of the Gaming Runtime, whose queue runs the callback of a card.</param>
        /// <param name="users">The XBOX user of the game, for whom the card opens.</param>
        /// <param name="clock">The clock of the time of each card, for the outcome line.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public XboxProfileCards(GamingRuntimeHost runtime, XboxUsers users, IMonotonicClock clock)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            _users = users ?? throw new ArgumentNullException(nameof(users));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        /// <summary>
        /// A card ended: its result, its HRESULT and its time,
        /// for the start-up's outcome line and its notice of a copy that is not registered.
        /// Raised from <see cref="Update"/>.
        /// </summary>
        public event Action<XboxCallEnd>? Ended;

        /// <inheritdoc />
        public bool IsAvailable
        {
            get
            {
                _thread.Verify();
#if MICROSOFT_GDK_SUPPORT
                return _runtime.IsRunning && _users.UserHandle is not null;
#else
                return false;
#endif
            }
        }

        /// <inheritdoc />
        public void Show(string confirmedXboxUserId)
        {
            _thread.Verify();
            var xboxUserId = XboxUserIdText.Parse(confirmedXboxUserId, nameof(confirmedXboxUserId));
            _cards.Add(new Card(xboxUserId, _clock.NowMilliseconds));
        }

        /// <summary>
        /// Opens the cards that wait, and raises <see cref="Ended"/> for each card that ended.
        /// Call it once a frame, after the dispatch of the host of the Gaming Runtime.
        /// </summary>
        public void Update()
        {
            _thread.Verify();

            foreach (var card in _cards)
            {
                if (!card.HasStarted)
                {
                    Open(card);
                }

                if (card.HasEnded)
                {
                    _ended.Add(card);
                }
            }

            if (_ended.Count == 0)
            {
                return;
            }

            _cards.RemoveAll(_hasEnded);

            foreach (var card in _ended)
            {
                Ended?.Invoke(
                    new XboxCallEnd(
                        card.Result,
                        card.Code,
                        TimeSpan.FromMilliseconds(_clock.NowMilliseconds - card.RequestedAt)));
            }

            _ended.Clear();
        }

        private void Open(Card card)
        {
#if MICROSOFT_GDK_SUPPORT
            if (!_runtime.IsRunning)
            {
                card.Finish(
                    PlatformResult.Fail(
                        PlatformStatus.Unavailable,
                        "The Xbox Gaming Runtime does not run, so no profile card can open."),
                    0);
                return;
            }

            if (_users.UserHandle is not { } user)
            {
                card.Finish(
                    PlatformResult.Fail(
                        PlatformStatus.NotSignedIn,
                        "No XBOX user is there, so no profile card can open."),
                    0);
                return;
            }

            card.Begin(_runtime.BeginCall());

            // When the card cannot open, Unity's GDK package calls back at once with the failure.
            Gdk.SDK.XGameUiShowPlayerProfileCardAsync(user, card.XboxUserId, card.Receive);
#else
            card.Finish(
                PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "This build was made without Unity's GDK support (MICROSOFT_GDK_SUPPORT)."),
                0);
#endif
        }

        /// <summary>
        /// One card: the player whose card it shows, its result, and the record that it keeps until its
        /// callback has run. The GDK calls <see cref="Receive"/> on the main thread, in the host's dispatch,
        /// or inside the call when the card cannot open. The call returns into native code, so it must not throw.
        /// </summary>
        private sealed class Card
        {
            private GdkCall? _record;

            public Card(ulong xboxUserId, long requestedAt)
            {
                XboxUserId = xboxUserId;
                RequestedAt = requestedAt;
            }

            public ulong XboxUserId { get; }

            /// <summary>The reading of the clock at the request.</summary>
            public long RequestedAt { get; }

            public bool HasStarted { get; private set; }

            /// <summary>True once the card has its result and holds no record.</summary>
            public bool HasEnded { get; private set; }

            public PlatformResult Result { get; private set; }

            public int Code { get; private set; }

            /// <summary>The call of the card starts now, with its record.</summary>
            public void Begin(GdkCall record)
            {
                HasStarted = true;
                _record = record;
            }

#if MICROSOFT_GDK_SUPPORT
            /// <summary>The callback of the card.</summary>
            public void Receive(int hresult)
                => Finish(ResultOf(hresult), hresult);

            private static PlatformResult ResultOf(int hresult)
            {
                if (hresult == Gdk.HR.E_ABORT)
                {
                    return PlatformResult.Canceled();
                }

                return Gdk.HR.FAILED(hresult)
                    ? PlatformResult.Fail(
                        PlatformStatus.Failed,
                        GdkCallText.Describe("XGameUiShowPlayerProfileCardAsync", hresult))
                    : PlatformResult.Ok();
            }
#endif

            /// <summary>The end of the card, with or without a call. It ends the record last.</summary>
            public void Finish(PlatformResult result, int code)
            {
                HasStarted = true;
                Result = result;
                Code = code;
                HasEnded = true;
                _record?.End();
            }
        }
    }
}

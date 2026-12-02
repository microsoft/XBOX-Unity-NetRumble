// Reads the gamertags of other players from the profiles of XBOX services, in batches, and keeps them for the account.
// Ported from Godot NetRumble profile_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using NetRumble.Platform;
#if MICROSOFT_GDK_SUPPORT
using Gdk = global::Unity.XGamingRuntime;
#endif

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// The counts of the reads of gamertags since the game started,
    /// for the start-up's outcome lines. They hold no Xbox ID and no name.
    /// </summary>
    public readonly struct ProfileBatchCounts
    {
        internal ProfileBatchCounts(int started, int ended, int namesKept, int lastCode, int open)
        {
            Started = started;
            Ended = ended;
            NamesKept = namesKept;
            LastCode = lastCode;
            Open = open;
        }

        /// <summary>The batches that started.</summary>
        public int Started { get; }

        /// <summary>The batches whose answer the reads took.</summary>
        public int Ended { get; }

        /// <summary>The gamertags that the reads kept.</summary>
        public int NamesKept { get; }

        /// <summary>The HRESULT of the last batch whose answer the reads took, or 0.</summary>
        public int LastCode { get; }

        /// <summary>
        /// The batches whose callback has not run yet, also a batch that <see cref="XboxProfiles.Clear"/> dropped.
        /// </summary>
        public int Open { get; }
    }

    /// <summary>
    /// Reads the gamertags of other players from the profiles of XBOX services (<c>XblProfileGetUserProfilesAsync</c>),
    /// in batches, once for each Xbox ID, and keeps them until <see cref="Clear"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Confirmed IDs only.</b> The caller asks only for an Xbox ID that
    /// the PlayFab adapter confirmed for the player whom Party authenticated.
    /// An ID that a player only claims is never asked for, so a made-up claim never shows a real gamertag.
    /// </para>
    /// <para>
    /// <b>Batches.</b> <see cref="Request"/> notes an ID, and <see cref="Update"/> starts one batch at a time,
    /// with every noted ID, when a new ID came. An ID that gave no name goes with the next batch again,
    /// when the next new ID comes, as Godot does at a change of the roster. So no read runs in each frame.
    /// A batch has no time limit of its own, as in Godot: nothing waits for a name, because the screens show a
    /// neutral label until it comes. The HTTP limits of XBOX services end each read (30 seconds for each HTTP attempt
    /// and a 20-second retry window, the defaults in the GDK headers), and NetRumble does not change these limits.
    /// </para>
    /// <para>
    /// <b>The name.</b> The display name that the platform chose for the title,
    /// else the gamertag. Both come from XBOX services, never from a player's text.
    /// </para>
    /// <para>
    /// The host of the Gaming Runtime and <see cref="XboxServicesHost"/> each keep a record of a
    /// batch until its callback has run, so neither the runtime nor XBOX services stop under it.
    /// An Xbox ID and a gamertag name a player: the class never writes them to a log.
    /// It counts its batches (<see cref="Counts"/>, <see cref="BatchEnded"/>),
    /// so the start-up can write outcome lines with counts and codes only. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class XboxProfiles
    {
        private readonly GamingRuntimeHost _runtime;
        private readonly XboxServicesHost _services;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly Dictionary<ulong, string> _gamertags = new Dictionary<ulong, string>();
        private readonly List<ulong> _waiting = new List<ulong>();

        // Every batch whose callback has not run yet, also the batches that Clear dropped.
        private readonly List<Batch> _calls = new List<Batch>();
        private readonly Predicate<Batch> _callbackRan = batch => batch.CallbackRan;
        private Batch? _batch;
        private bool _hasNewId;
        private int _started;
        private int _ended;
        private int _namesKept;
        private int _lastCode;

        /// <param name="runtime">The host of the Gaming Runtime, whose queue runs the callback of a batch.</param>
        /// <param name="services">The game's XBOX services, which give the services context.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public XboxProfiles(GamingRuntimeHost runtime, XboxServicesHost services)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            _services = services ?? throw new ArgumentNullException(nameof(services));
        }

        /// <summary>
        /// A batch ended, and the reads took its answer.
        /// It gives the counts after that batch. Raised from <see cref="Update"/>.
        /// </summary>
        public event Action<ProfileBatchCounts>? BatchEnded;

        /// <summary>
        /// A number that changes each time a gamertag arrives, and each time the gamertags are cleared.
        /// </summary>
        public int Version { get; private set; }

        /// <summary>The counts of the batches since the game started.</summary>
        public ProfileBatchCounts Counts
        {
            get
            {
                _thread.Verify();
                var open = 0;

                foreach (var call in _calls)
                {
                    if (!call.CallbackRan)
                    {
                        open++;
                    }
                }

                return new ProfileBatchCounts(_started, _ended, _namesKept, _lastCode, open);
            }
        }

        /// <summary>Gets the gamertag of an Xbox ID, when it arrived. Allocates nothing.</summary>
        public bool TryGetGamertag(ulong xboxUserId, [MaybeNullWhen(false)] out string gamertag)
        {
            _thread.Verify();
            return _gamertags.TryGetValue(xboxUserId, out gamertag);
        }

        /// <summary>
        /// Notes a confirmed Xbox ID whose gamertag the game needs. The next update reads it.
        /// Does nothing for an ID that has its gamertag, or that waits or is read already.
        /// </summary>
        public void Request(ulong xboxUserId)
        {
            _thread.Verify();

            if (xboxUserId == 0
                || _gamertags.ContainsKey(xboxUserId)
                || _waiting.Contains(xboxUserId)
                || _batch?.Asks(xboxUserId) == true)
            {
                return;
            }

            _waiting.Add(xboxUserId);
            _hasNewId = true;
        }

        /// <summary>
        /// Forgets every gamertag and every noted ID, for example when the account leaves, because the reads
        /// used its services context. A batch that still runs ends in XBOX services, and its answer is dropped.
        /// </summary>
        public void Clear()
        {
            _thread.Verify();
            _batch?.Drop();
            _batch = null;
            _waiting.Clear();
            _hasNewId = false;

            if (_gamertags.Count > 0)
            {
                _gamertags.Clear();
                Version++;
            }
        }

        /// <summary>
        /// Keeps the names of a batch that ended, and starts the next batch when a new ID came.
        /// Call it once a frame. Raises <see cref="BatchEnded"/> for a batch that ended.
        /// </summary>
        public void Update()
        {
            _thread.Verify();
            _calls.RemoveAll(_callbackRan);

            if (_batch is { HasAnswer: true } ended)
            {
                _batch = null;
                _ended++;
                _lastCode = ended.Code;
                Keep(ended);
                BatchEnded?.Invoke(Counts);
            }

            if (_batch is null && _hasNewId)
            {
                StartBatch();
            }
        }

        private void StartBatch()
        {
            var asked = _waiting.ToArray();
            _waiting.Clear();
            _hasNewId = false;

#if MICROSOFT_GDK_SUPPORT
            // Without the runtime or a services context, no read can start: the IDs wait for the next batch.
            if (!_runtime.IsRunning || _services.TryGetContext(out var handle).Failed || handle is null)
            {
                _waiting.AddRange(asked);
                return;
            }

            var batch = new Batch(asked, _runtime.BeginCall(), _services);
            _batch = batch;
            _calls.Add(batch);
            _started++;
            _services.BeginCall();

            // When the read cannot start, Unity's GDK package calls back at once with the failure.
            Gdk.SDK.XBL.XblProfileGetUserProfilesAsync(handle, asked, batch.Receive);
#else
            _waiting.AddRange(asked);
#endif
        }

        // Keeps each name of the batch. An ID that gave no name goes with the next batch.
        private void Keep(Batch ended)
        {
            var added = false;

            foreach (var (xboxUserId, name) in ended.Names)
            {
                if (_gamertags.TryAdd(xboxUserId, name))
                {
                    added = true;
                    _namesKept++;
                }
            }

            foreach (var xboxUserId in ended.Asked)
            {
                if (!_gamertags.ContainsKey(xboxUserId) && !_waiting.Contains(xboxUserId))
                {
                    _waiting.Add(xboxUserId);
                }
            }

            if (added)
            {
                Version++;
            }
        }

        /// <summary>
        /// One batch: the IDs that it asked for, the names that came, and the two records that it keeps until
        /// its callback has run. The GDK calls <see cref="Receive"/> on the main thread, in the host's dispatch,
        /// or inside the call when the read cannot start. The call returns into native code, so it must not throw.
        /// </summary>
        private sealed class Batch
        {
            private readonly GdkCall _record;
            private readonly XboxServicesHost _services;
            private readonly List<(ulong XboxUserId, string Name)> _names = new List<(ulong, string)>();
#if MICROSOFT_GDK_SUPPORT
            private bool _dropped;
#endif

            public Batch(ulong[] asked, GdkCall record, XboxServicesHost services)
            {
                Asked = asked;
                _record = record;
                _services = services;
            }

            public ulong[] Asked { get; }

            public bool HasAnswer { get; private set; }

            /// <summary>True once the GDK has called the batch back, also after a drop.</summary>
            public bool CallbackRan { get; private set; }

            /// <summary>The HRESULT of the read, once the batch has its answer.</summary>
            public int Code { get; private set; }

            public List<(ulong XboxUserId, string Name)> Names => _names;

            public bool Asks(ulong xboxUserId) => Array.IndexOf(Asked, xboxUserId) >= 0;

#if MICROSOFT_GDK_SUPPORT
            /// <summary>The callback of the batch. It keeps the names unless the caller dropped the batch.</summary>
            public void Receive(int hresult, Gdk.XblUserProfile[]? profiles)
            {
                if (!_dropped)
                {
                    Keep(hresult, profiles);
                }

                CallbackRan = true;
                _services.EndCall();

                // Last: nothing of the batch is left open that nobody owns.
                _record.End();
            }

            private void Keep(int hresult, Gdk.XblUserProfile[]? profiles)
            {
                HasAnswer = true;
                Code = hresult;

                if (Gdk.HR.FAILED(hresult) || profiles is null)
                {
                    return;
                }

                foreach (var profile in profiles)
                {
                    // Only an ID that the batch asked for gets a name.
                    if (profile is null || !Asks(profile.XboxUserId))
                    {
                        continue;
                    }

                    var name = NameOf(profile);

                    if (name.Length > 0)
                    {
                        _names.Add((profile.XboxUserId, name));
                    }
                }
            }

            // The display name that the platform chose for the title, else the gamertag.
            private static string NameOf(Gdk.XblUserProfile profile)
            {
                var name = profile.GameDisplayName?.Trim() ?? string.Empty;
                return name.Length > 0 ? name : profile.Gamertag?.Trim() ?? string.Empty;
            }
#endif

            /// <summary>The caller no longer waits for the names.</summary>
            public void Drop()
            {
#if MICROSOFT_GDK_SUPPORT
                _dropped = true;
#endif
            }
        }
    }
}

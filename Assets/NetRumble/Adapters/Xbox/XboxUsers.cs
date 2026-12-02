// The game's XBOX user: it adds the user who started the game, without asking the player, and owns that user's handle.
// The add follows Godot NetRumble identity_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
#if MICROSOFT_GDK_SUPPORT
using System.Globalization;
using Gdk = global::Unity.XGamingRuntime;
#endif

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// The game's XBOX user. It adds the default user, the user who started the game, without
    /// a question to the player. It reads the user's XBOX user ID, gamertag and age group, makes the
    /// <see cref="PlatformUser"/>, and owns the user's handle until the game removes the user.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble uses the simplified user model of the GDK, as Godot NetRumble does. The platform
    /// gives the game the user who started it, and it refuses an add that shows the system's
    /// sign-in window. So this class asks only for the default user, silently, and the add has no
    /// step with a user interface. When no XBOX account is signed in, the add ends with
    /// <see cref="PlatformStatus.NotSignedIn"/>: the player signs in to the Xbox app, then tries
    /// again.
    /// </para>
    /// <para>
    /// <b>The handle.</b> This object owns the handle of the user from the end of a successful add until
    /// <see cref="RemoveUser"/> or <see cref="Dispose"/>, and it closes the handle there, once. Other code only borrows
    /// it: PlayFab sign-in reads it through <c>UserHandle</c>, and never closes it. Before it closes the handle,
    /// it raises <c>UserClosing</c>, so that a borrower that keeps the user, such as the achievements manager,
    /// lets go of it first. A failed add closes the handle that it got, so it keeps nothing. When nobody waits for
    /// an add any more, after <see cref="CancelAdd"/>, a removal or the end, the user that the GDK gives later is
    /// closed as soon as it comes. A user who signs out of the system stays until the game removes it, because a
    /// PlayFab call can still read its handle: an add then ends with <see cref="PlatformStatus.NotSignedIn"/>,
    /// and <see cref="HoldsUserWhoLeft"/> tells the game to remove that user first.
    /// </para>
    /// <para>
    /// <b>The changes of the user.</b> From its first add, this object follows the change events
    /// that the GDK gives for the users of the device. It keeps only the changes of its own user,
    /// and <see cref="TryTakeChange"/> gives them as the kinds of <see cref="AccountChange"/>: the
    /// user starts to sign out, has signed out, signed in again, its privileges changed, or its
    /// gamertag changed. For a new gamertag, it reads the classic gamertag again, and it gives the
    /// change only when that gamertag is not the one that the game has: the name of
    /// <see cref="CurrentUser"/> then gives the new one, and so does every player that shares that
    /// name. It leaves out a new gamer picture: the gamer pictures keep their own lifetime, as MonoGame's
    /// picture cache does (<see cref="XboxGamerPictures"/>).
    /// <see cref="CheckCommunications"/> checks the communications privilege of the user at the
    /// point of use.
    /// </para>
    /// <para>
    /// <b>The order at the end.</b> Sign the player out of PlayFab first, so that nothing uses the
    /// handle any more. Then call <see cref="Dispose"/>. Stop the Gaming Runtime last. An add that
    /// still runs keeps a record of the host of the Gaming Runtime until its callback has run, so
    /// the host stops the runtime only after that callback has closed the user that nobody waits for.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Use this object on the main thread only. Its add completes through the GDK
    /// task queue of <see cref="GamingRuntimeHost"/>, which runs every GDK callback on the main
    /// thread. The callback only keeps the answer. <see cref="Update"/> reads the user and ends
    /// the add, so a task ends only from the update, as for NetRumble's other services. The GDK
    /// does not say on which port of that queue it gives a change event. On the work port, the
    /// thread of Unity's GDK package would run the callback, not the main thread. So the callback
    /// of a change only keeps the change, under a lock, and the game takes it on the main thread.
    /// </para>
    /// <para>
    /// Only a build with "Build for Microsoft GDK" on compiles the GDK calls. In every other build,
    /// and while the Gaming Runtime does not run, the add ends with
    /// <see cref="PlatformStatus.Unavailable"/>.
    /// </para>
    /// <para>
    /// <b>The controllers of the user.</b> From its first add, this object also follows the
    /// pairings of controllers with the device's users. It keeps the controllers that the system
    /// pairs with its own user, and <see cref="ControllerPairing"/> tells whether that user has
    /// one. No GDK call of Unity's package lists them, so the answer is unknown until the first
    /// change names the user. The pairings only tell the game when the player's controller goes
    /// away, so a refusal of their registration ends no add.
    /// </para>
    /// <para>
    /// This class writes three log lines: a warning when it cannot follow the pairings, one when
    /// it cannot read a new gamertag, and one when it cannot read the age group of the user that an
    /// add gives. The raw detail of a failed add names the GDK call and its HRESULT, and never the
    /// user's XBOX user ID or gamertag.
    /// </para>
    /// </remarks>
    public sealed class XboxUsers : IDisposable
    {
        private readonly GamingRuntimeHost _runtime;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly Queue<TaskCompletionSource<PlatformResult>> _canceled =
            new Queue<TaskCompletionSource<PlatformResult>>();
        private TaskCompletionSource<PlatformResult>? _add;

        // The result of the running add when it is known without an answer of the GDK.
        private PlatformResult? _knownResult;
        private bool _disposed;
#if MICROSOFT_GDK_SUPPORT
        private readonly ChangeMailbox _changes = new ChangeMailbox();
        private AddAnswer? _answer;
        private Gdk.XUserHandle? _userHandle;

        // The local ID of the user of the handle. A change event of the GDK names its user by this ID.
        private ulong _userLocalId;

        // The gamertag of the user of the handle: the name of CurrentUser, and of every player that shares that name.
        private LiveGamertag? _gamertag;

        // The registration for the change events of the device's users, from the first add until the end.
        private Gdk.XUserChangeRegistrationToken? _changeRegistration;

        // The pairings of controllers with the device's users,
        // from the callback of the GDK until the update takes them.
        private readonly PairingMailbox _pairings = new PairingMailbox();

        // The registration for the changes of the pairings,
        // from the first add until the end. Null when the GDK refused it.
        private Gdk.XUserDeviceAssociationChangedRegistrationToken? _pairingRegistration;

        // The controllers that the system has paired with the user of the handle,
        // by their device IDs, and whether the system has reported a pairing of that user yet.
        private readonly HashSet<string> _pairedControllers = new HashSet<string>();
        private bool _pairingReported;
#endif

        /// <param name="runtime">
        /// The host of the Gaming Runtime. The add needs the runtime, and it completes through
        /// the host's task queue.
        /// </param>
        public XboxUsers(GamingRuntimeHost runtime)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        }

        /// <summary>
        /// The XBOX player of the last successful add, or null. Each add that reads a user makes a
        /// new object.
        /// </summary>
        public PlatformUser? CurrentUser { get; private set; }

        /// <summary>
        /// The age group of the user of <see cref="CurrentUser"/>, as the add read it (XR-013).
        /// The online account decides with it whether PlayFab may make an account for the player.
        /// <see cref="PlatformAgeGroup.Unknown"/> when no user is there, when the read failed,
        /// and in a build without the GDK. No log line and no screen shows it.
        /// </summary>
        public PlatformAgeGroup AgeGroup { get; private set; }

        /// <summary>
        /// The HRESULT of the GDK call that made the last add fail: the add itself, or the read of the user's
        /// XBOX user ID or gamertag. 0 when the last add worked, or ended without an answer of the GDK.
        /// The start-up writes it in its outcome line, in place of the raw detail of the result.
        /// </summary>
        public int LastAddCode { get; private set; }

#if MICROSOFT_GDK_SUPPORT
        /// <summary>
        /// The handle of the user of <see cref="CurrentUser"/> is about to close: the game removes the user,
        /// or the end has come. Raised on the main thread, while the handle is still open,
        /// so that a holder of the user, such as the achievements manager, lets go of it first.
        /// </summary>
        public event Action? UserClosing;

        /// <summary>
        /// The handle of the user of <see cref="CurrentUser"/>, or null. PlayFab sign-in reads it.
        /// </summary>
        /// <remarks>
        /// This object owns the handle. Never close it, and never keep it: <see cref="RemoveUser"/> and
        /// <see cref="Dispose"/> close it. Read it on the main thread.
        /// </remarks>
        public Gdk.XUserHandle? UserHandle => _userHandle;
#endif

        /// <summary>
        /// True when this object holds a user who has signed out of the system, or is signing out. An add ends with
        /// NotSignedIn then: remove that user first, once nothing reads its handle any more.
        /// </summary>
        public bool HoldsUserWhoLeft
        {
            get
            {
                _thread.Verify();
#if MICROSOFT_GDK_SUPPORT
                return _userHandle is not null && !IsSignedIn(_userHandle);
#else
                return false;
#endif
            }
        }

        /// <summary>
        /// What the system has said about the controllers that it pairs with the user of <see cref="CurrentUser"/>.
        /// Unknown until the first change of a pairing names that user, because no GDK call of
        /// Unity's package lists them, and in a build without the GDK. The update takes the changes.
        /// </summary>
        public ControllerPairing ControllerPairing
        {
            get
            {
                _thread.Verify();
#if MICROSOFT_GDK_SUPPORT
                if (_userHandle is null || !_pairingReported)
                {
                    return ControllerPairing.Unknown;
                }

                return _pairedControllers.Count > 0 ? ControllerPairing.HasController : ControllerPairing.NoController;
#else
                return ControllerPairing.Unknown;
#endif
            }
        }

        /// <summary>
        /// Takes the next change that the system has made to the user of <see cref="CurrentUser"/>,
        /// as a kind of account change. Changes of other users of the device, and changes of a user that
        /// this object no longer holds, are dropped. For a new gamertag, it reads the gamertag first:
        /// a change that leaves the classic gamertag as it was, or whose read fails, is dropped too.
        /// </summary>
        /// <returns>True with the change, or false when no change of this user waits.</returns>
        public bool TryTakeChange(out AccountChange change)
        {
            _thread.Verify();
#if MICROSOFT_GDK_SUPPORT
            // While an add runs, the changes wait: the local ID of the user that the add gives is not known yet.
            if (_userHandle is null && _answer is not null)
            {
                change = default;
                return false;
            }

            while (_changes.TryTake(out var user, out var gdkChange))
            {
                if (_userHandle is null || user != _userLocalId || KindOf(gdkChange) is not { } kind)
                {
                    continue;
                }

                // The game shows the classic gamertag, which can stay the same when the rest of the gamertag changes.
                if (kind == AccountChange.GamertagChanged && !TryTakeNewGamertag(_userHandle))
                {
                    continue;
                }

                change = kind;
                return true;
            }
#endif
            change = default;
            return false;
        }

        /// <summary>
        /// Checks now whether the user of <see cref="CurrentUser"/> may use real-time voice and text chat: the
        /// communications privilege of the account. The answer can change at any time, so check it at the point of use.
        /// </summary>
        /// <returns>
        /// Ok when the account has the privilege. NoPrivilege when the settings of the account deny it,
        /// with the reason of the GDK in the raw detail. NotSignedIn when this object holds no user,
        /// when the user has signed out, or when the account needs a fix in the system's window.
        /// Unavailable in a build without the GDK. Failed when the check failed.
        /// </returns>
        public PlatformResult CheckCommunications()
        {
            _thread.Verify();
#if MICROSOFT_GDK_SUPPORT
            if (_userHandle is null)
            {
                return PlatformResult.Fail(
                    PlatformStatus.NotSignedIn,
                    "No XBOX user is there, so XUserCheckPrivilege cannot run.");
            }

            int result = Gdk.SDK.XUserCheckPrivilege(
                _userHandle,
                Gdk.XUserPrivilegeOptions.None,
                Gdk.XUserPrivilege.Communications,
                out bool hasPrivilege,
                out var denial);

            if (Gdk.HR.FAILED(result))
            {
                var status = result == Gdk.HR.E_GAMEUSER_SIGNED_OUT
                    || result == Gdk.HR.E_GAMEUSER_RESOLVE_USER_ISSUE_REQUIRED
                    ? PlatformStatus.NotSignedIn
                    : PlatformStatus.Failed;
                return PlatformResult.Fail(status, GdkCallText.Describe("XUserCheckPrivilege", result));
            }

            return hasPrivilege
                ? PlatformResult.Ok()
                : PlatformResult.Fail(
                    PlatformStatus.NoPrivilege,
                    "XUserCheckPrivilege denied the communications privilege: " + denial + ".");
#else
            return PlatformResult.Fail(
                PlatformStatus.Unavailable,
                "This build was made without Unity's GDK support (MICROSOFT_GDK_SUPPORT).");
#endif
        }

        /// <summary>
        /// Adds the default XBOX user without a question to the player, and makes
        /// <see cref="CurrentUser"/> from the user.
        /// </summary>
        /// <returns>
        /// A task that <see cref="Update"/> ends. It ends with Ok when <see cref="CurrentUser"/>
        /// holds the player, and with Canceled when <see cref="RemoveUser"/> stopped the add.
        /// It ends with NotSignedIn when no XBOX account is signed in, or when the account needs a fix
        /// in the system's window. It ends with NoPackageIdentity when the game configuration gives the
        /// title no identity that XBOX services know, with Unavailable when the Gaming Runtime does not
        /// run, and with Failed for every other failure, also when the GDK's change events of the users
        /// cannot be followed. The task never faults. One add runs at a time:
        /// a call while one runs gets the same task. When the user of an earlier add is still signed in,
        /// the add ends with Ok and keeps that user. When that user has signed out, the add ends with
        /// NotSignedIn and keeps that user too: remove it with <see cref="RemoveUser"/> once nothing reads
        /// its handle any more, then add again.
        /// </returns>
        /// <exception cref="ObjectDisposedException">The object was disposed.</exception>
        public Task<PlatformResult> AddDefaultUserAsync()
        {
            _thread.Verify();

            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(XboxUsers));
            }

            if (_add is null)
            {
                // The add counts as running only after its start has returned,
                // so a start that throws leaves no add behind.
                LastAddCode = 0;
                var knownResult = StartAdd();
                _add = new TaskCompletionSource<PlatformResult>();
                _knownResult = knownResult;
            }

            return _add.Task;
        }

        /// <summary>
        /// Removes the user: it closes the user's handle, and <see cref="CurrentUser"/> is null
        /// when this returns. An add that runs ends with Canceled at the next update. Sign the
        /// player out of PlayFab first, and remove the user only once no PlayFab call can still
        /// read its handle.
        /// </summary>
        public void RemoveUser()
        {
            _thread.Verify();
            CloseUser();
            StopAdd();
        }

        /// <summary>
        /// Stops the add that runs, if any: its task ends with Canceled at the next update, and the
        /// user that the GDK gives later is closed when it comes. The user of an earlier add stays,
        /// with its handle, so a PlayFab call that still reads that handle keeps it.
        /// </summary>
        public void CancelAdd()
        {
            _thread.Verify();
            StopAdd();
        }

        /// <summary>
        /// Ends the add when its result is known: it reads the user that the GDK gave, makes
        /// <see cref="CurrentUser"/>, and ends the task. Then it takes the changes of the pairings of
        /// controllers. Call it once a frame on the main thread, after the host has run the GDK
        /// callbacks of the frame.
        /// </summary>
        public void Update()
        {
            _thread.Verify();

            while (_canceled.Count > 0)
            {
                _canceled.Dequeue().SetResult(PlatformResult.Canceled());
            }

            EndAddWhenKnown();
#if MICROSOFT_GDK_SUPPORT
            TakePairings();
#endif
        }

        /// <summary>
        /// Closes the user's handle at the end, and stops following the change events of the
        /// users. An add that runs ends with Canceled at once, because no update follows. Call it
        /// after the PlayFab adapter has shut down, and before the host of the Gaming Runtime stops. A
        /// second call does nothing.
        /// </summary>
        public void Dispose()
        {
            _thread.Verify();

            if (_disposed)
            {
                return;
            }

            _disposed = true;
            StopFollowingChanges();
            CloseUser();
            StopAdd();

            while (_canceled.Count > 0)
            {
                _canceled.Dequeue().SetResult(PlatformResult.Canceled());
            }
        }

        /// <summary>Starts an add. Returns its result when it is known now, or null while the GDK works.</summary>
        private PlatformResult? StartAdd()
        {
            // Every GDK call needs the Gaming Runtime, and the add completes through the host's task queue.
            if (!_runtime.IsRunning)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "The Xbox Gaming Runtime does not run, so no XBOX user can sign in.");
            }

#if MICROSOFT_GDK_SUPPORT
            if (_userHandle is not null)
            {
                // A user from an earlier add still counts while it is signed in, as in Godot. A user who has
                // signed out stays until the game removes it, because a PlayFab call can still read its handle.
                return IsSignedIn(_userHandle)
                    ? PlatformResult.Ok()
                    : PlatformResult.Fail(
                        PlatformStatus.NotSignedIn,
                        "The XBOX user of the last add has signed out. Remove that user before the next add.");
            }

            // The changes are followed before the first add, so no change of the user that the add gives is missed.
            if (FollowChanges() is { } notFollowed)
            {
                return notFollowed;
            }

            StartSilentAdd();
            return null;
#else
            // A build without Unity's GDK support never runs the Gaming Runtime, so the check above has ended the add.
            return PlatformResult.Fail(
                PlatformStatus.Unavailable,
                "This build was made without Unity's GDK support (MICROSOFT_GDK_SUPPORT).");
#endif
        }

        /// <summary>Ends the add that runs when its result is known, and its task with it.</summary>
        private void EndAddWhenKnown()
        {
            if (_add is null)
            {
                return;
            }

            var result = _knownResult ?? TakeAnswer();

            if (result is not { } ended)
            {
                return;
            }

            // The add ends before its task does, so a call from a continuation of the task sees no running add.
            var add = _add;
            _add = null;
            _knownResult = null;
            add.SetResult(ended);
        }

        /// <summary>Stops the add that runs, if any. Its task ends with Canceled at the next update.</summary>
        private void StopAdd()
        {
            if (_add is null)
            {
                return;
            }

            _canceled.Enqueue(_add);
            _add = null;
            _knownResult = null;
#if MICROSOFT_GDK_SUPPORT
            _answer?.Abandon();
            _answer = null;
#endif
        }

        /// <summary>
        /// Forgets the player, and closes the handle of its user once.
        /// Changes and pairings of that user that wait are dropped.
        /// </summary>
        private void CloseUser()
        {
            CurrentUser = null;
            AgeGroup = PlatformAgeGroup.Unknown;
#if MICROSOFT_GDK_SUPPORT
            var user = _userHandle;

            // While the handle is still open, so that a holder of the user lets go of it first.
            if (user is not null)
            {
                UserClosing?.Invoke();
            }

            _userHandle = null;
            _userLocalId = 0;
            _gamertag = null;
            _changes.Clear();
            _pairings.Clear();
            _pairedControllers.Clear();
            _pairingReported = false;
            Gdk.SDK.XUserCloseHandle(user);
#endif
        }

        /// <summary>
        /// Stops following the change events and the pairings of the users,
        /// at the end. Nothing in the game reads a change after it.
        /// </summary>
        private void StopFollowingChanges()
        {
#if MICROSOFT_GDK_SUPPORT
            _changes.Close();
            _pairings.Close();

            var pairingRegistration = _pairingRegistration;
            _pairingRegistration = null;

            if (pairingRegistration is not null)
            {
                // As for the change events below: after the wait, no callback of the pairings runs any more.
                _ = Gdk.SDK.XUserUnregisterForDeviceAssociationChanged(pairingRegistration, true);
                pairingRegistration.Dispose();
            }

            var registration = _changeRegistration;
            _changeRegistration = null;

            if (registration is null)
            {
                return;
            }

            // The wait makes sure that no callback runs after the call, so the callback's handle can be freed next.
            // No callback waits for the main thread, so the wait cannot block on this thread.
            _ = Gdk.SDK.XUserUnregisterForChangeEvent(registration, true);
            registration.Dispose();
#endif
        }

#if MICROSOFT_GDK_SUPPORT
        /// <summary>
        /// Follows the change events of the device's users, once, from the first add until the end.
        /// Returns the failure of the registration, or null when the changes are followed.
        /// </summary>
        private PlatformResult? FollowChanges()
        {
            if (_changeRegistration is not null)
            {
                return null;
            }

            // The registration uses the task queue of Unity's GDK package, the queue of the host.
            int result = Gdk.SDK.XUserRegisterForChangeEvent(_changes.Receive, out var registration);

            if (Gdk.HR.FAILED(result) || registration is null)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Failed,
                    GdkCallText.Describe("XUserRegisterForChangeEvent", result));
            }

            _changeRegistration = registration;
            FollowPairings();
            return null;
        }

        /// <summary>
        /// Follows the pairings of controllers with the device's users, once, from the first add until the end.
        /// The pairings only tell the game when the player's controller goes away, so a refusal ends no add:
        /// the game then counts the gamepads instead, and the log says so once.
        /// </summary>
        private void FollowPairings()
        {
            // Unity's GDK package has no form of this call with its own task queue.
            // A null queue is the process task queue, whose callbacks can run on a
            // thread of the pool, so the callback only keeps the change, under a lock.
            int result = Gdk.SDK.XUserRegisterForDeviceAssociationChanged(
                null,
                IntPtr.Zero,
                _pairings.Receive,
                out var registration);

            if (Gdk.HR.FAILED(result) || registration is null)
            {
                UnityEngine.Debug.LogWarning(
                    "NetRumble XBOX user: "
                        + "the game cannot follow the controllers that the system pairs with the player, "
                        + "so it counts the gamepads instead. "
                    + GdkCallText.Describe("XUserRegisterForDeviceAssociationChanged", result));
                return;
            }

            _pairingRegistration = registration;
        }

        /// <summary>
        /// Takes the changes of the pairings that the GDK has reported since the last update. A controller that
        /// the system pairs with the user of the handle counts, and so does one that it takes away from that user.
        /// While an add runs, the changes wait, because the local ID of its user is not known yet.
        /// </summary>
        private void TakePairings()
        {
            if (_userHandle is null && _answer is not null)
            {
                return;
            }

            while (_pairings.TryTake(out var device, out var oldUser, out var newUser))
            {
                if (_userHandle is null)
                {
                    continue;
                }

                if (newUser == _userLocalId)
                {
                    _pairingReported = true;
                    _pairedControllers.Add(device);
                }
                else if (oldUser == _userLocalId)
                {
                    _pairedControllers.Remove(device);
                }
            }
        }

        private void StartSilentAdd()
        {
            // The host keeps a record of the add until its callback has run, and it stops the runtime only after that.
            var answer = new AddAnswer(_runtime.BeginCall());

            // The silent add is the only add that the simplified user model allows. When the add cannot start,
            // Unity's GDK package calls back at once with the failure, so the answer holds every outcome.
            _ = Gdk.SDK.XUserAddAsync(Gdk.XUserAddOptions.AddDefaultUserSilently, answer.Receive);
            _answer = answer;
        }

        /// <summary>The result of the add once the GDK has answered, or null while it works.</summary>
        private PlatformResult? TakeAnswer()
        {
            var answer = _answer;

            if (answer is null || !answer.HasArrived)
            {
                return null;
            }

            // From here, this object owns the user of the answer.
            _answer = null;
            var user = answer.User;

            if (Gdk.HR.FAILED(answer.Result))
            {
                Gdk.SDK.XUserCloseHandle(user);
                LastAddCode = answer.Result;
                return PlatformResult.Fail(
                    StatusOfFailedAdd(answer.Result),
                    GdkCallText.Describe("XUserAddAsync", answer.Result));
            }

            if (user is null)
            {
                return PlatformResult.Fail(PlatformStatus.Failed, "XUserAddAsync succeeded, but it gave no user.");
            }

            // A sign-in is all or nothing: a user whose XBOX user ID or gamertag cannot be read is closed again.
            var player = ReadPlayer(user, out var failure, out int readCode);

            if (player is null)
            {
                Gdk.SDK.XUserCloseHandle(user);
                LastAddCode = readCode;
                return failure;
            }

            // The change events of the GDK name a user by its local ID, so the game reads it once, here. Changes that
            // came for this user while the add ran stay in the mailbox, so a sign-out during the add is not lost.
            int localIdResult = Gdk.SDK.XUserGetLocalId(user, out var localId);

            if (Gdk.HR.FAILED(localIdResult) || localId is null)
            {
                Gdk.SDK.XUserCloseHandle(user);
                return PlatformResult.Fail(
                    PlatformStatus.Failed,
                    GdkCallText.Describe("XUserGetLocalId", localIdResult));
            }

            _userHandle = user;
            _userLocalId = localId.Value;
            _gamertag = player.AccountName as LiveGamertag;
            AgeGroup = ReadAgeGroup(user);
            CurrentUser = player;
            return PlatformResult.Ok();
        }

        /// <summary>
        /// Reads the XBOX user ID and the gamertag of a user, and makes the player from them. Returns
        /// null, with the reason in <paramref name="failure"/> and the HRESULT of a failed read in
        /// <paramref name="code"/>, when a read fails.
        /// </summary>
        private static PlatformUser? ReadPlayer(Gdk.XUserHandle user, out PlatformResult failure, out int code)
        {
            code = 0;
            int idResult = Gdk.SDK.XUserGetId(user, out ulong xboxUserId);

            if (Gdk.HR.FAILED(idResult))
            {
                code = idResult;
                failure = PlatformResult.Fail(PlatformStatus.Failed, GdkCallText.Describe("XUserGetId", idResult));
                return null;
            }

            // The classic gamertag is the name that Godot NetRumble shows for its own player, and gives to PlayFab as
            // the display name. It is plain ASCII, so the PlayFab adapter, which takes only printable ASCII there,
            // accepts it.
            int gamertagResult =
                Gdk.SDK.XUserGetGamertag(user, Gdk.XUserGamertagComponent.Classic, out string? gamertag);

            if (Gdk.HR.FAILED(gamertagResult))
            {
                code = gamertagResult;
                failure = PlatformResult.Fail(
                    PlatformStatus.Failed,
                    GdkCallText.Describe("XUserGetGamertag", gamertagResult));
                return null;
            }

            if (gamertag is null || string.IsNullOrWhiteSpace(gamertag))
            {
                failure = PlatformResult.Fail(PlatformStatus.Failed, "XUserGetGamertag gave no gamertag.");
                return null;
            }

            // The XBOX user ID never changes for an account, and its decimal digits are safe as a folder name,
            // so it is also the local ID.
            var id = xboxUserId.ToString(CultureInfo.InvariantCulture);
            failure = PlatformResult.Ok();
            return new PlatformUser(id, new LiveGamertag(gamertag), id);
        }

        /// <summary>
        /// Reads the age group of <paramref name="user"/> (XR-013).
        /// A read that fails gives <see cref="PlatformAgeGroup.Unknown"/>,
        /// the restrictive answer, and a warning with its HRESULT, and the add goes on.
        /// </summary>
        private static PlatformAgeGroup ReadAgeGroup(Gdk.XUserHandle user)
        {
            int result = Gdk.SDK.XUserGetAgeGroup(user, out var ageGroup);

            if (Gdk.HR.FAILED(result))
            {
                UnityEngine.Debug.LogWarning(
                    "NetRumble XBOX user: "
                        + "the game cannot read the age group of the player, so it counts it as unknown, "
                        + "and PlayFab may make no account for the player (XR-013). "
                    + GdkCallText.Describe("XUserGetAgeGroup", result));
                return PlatformAgeGroup.Unknown;
            }

            return ageGroup switch
            {
                Gdk.XUserAgeGroup.Adult => PlatformAgeGroup.Adult,
                Gdk.XUserAgeGroup.Teen => PlatformAgeGroup.Teen,
                Gdk.XUserAgeGroup.Child => PlatformAgeGroup.Child,
                _ => PlatformAgeGroup.Unknown,
            };
        }

        /// <summary>
        /// Reads the classic gamertag of <paramref name="user"/> again, after the system reported a change of
        /// the gamertag, and gives it to the name of <see cref="CurrentUser"/>. False when the read failed,
        /// or when the gamertag is the one that the game has: the change then reaches no screen.
        /// </summary>
        private bool TryTakeNewGamertag(Gdk.XUserHandle user)
        {
            if (_gamertag is null)
            {
                return false;
            }

            int result = Gdk.SDK.XUserGetGamertag(user, Gdk.XUserGamertagComponent.Classic, out string? gamertag);

            if (Gdk.HR.FAILED(result))
            {
                WarnGamertagNotRead(GdkCallText.Describe("XUserGetGamertag", result));
                return false;
            }

            if (gamertag is null || string.IsNullOrWhiteSpace(gamertag))
            {
                WarnGamertagNotRead("XUserGetGamertag gave no gamertag.");
                return false;
            }

            if (string.Equals(gamertag, _gamertag.Current, StringComparison.Ordinal))
            {
                return false;
            }

            _gamertag.Take(gamertag);
            return true;
        }

        private static void WarnGamertagNotRead(string detail)
            => UnityEngine.Debug.LogWarning(
                "NetRumble XBOX user: "
                    + "the gamertag changed, but the game cannot read the new one, so it keeps the old one. "
                    + detail);

        private static bool IsSignedIn(Gdk.XUserHandle user)
            => Gdk.HR.SUCCEEDED(Gdk.SDK.XUserGetState(user, out var state)) && state == Gdk.XUserState.SignedIn;

        /// <summary>
        /// The kind of account change of a change event of the GDK,
        /// or null for a change that NetRumble does not report.
        /// </summary>
        private static AccountChange? KindOf(Gdk.XUserChangeEvent change) => change switch
        {
            Gdk.XUserChangeEvent.SigningOut => AccountChange.SigningOut,
            Gdk.XUserChangeEvent.SignedOut => AccountChange.SignedOut,
            Gdk.XUserChangeEvent.SignedInAgain => AccountChange.SignedInAgain,
            Gdk.XUserChangeEvent.Privileges => AccountChange.PrivilegesChanged,
            Gdk.XUserChangeEvent.Gamertag => AccountChange.GamertagChanged,

            // A new gamer picture needs no change: the gamer pictures keep their own lifetime (XboxGamerPictures).
            Gdk.XUserChangeEvent.GamerPicture => null,
            _ => null,
        };

        // Unity's GDK package 1.7.0 names the first code only as XO_E_CONTENT_ISOLATION,
        // and the other four not at all, so this class declares them with the names of the GDK's XGameErr.h.
        // The title is not allowed in the device's sandbox, or no user who may use that sandbox is signed in.
        private const int UserNotInSandbox = unchecked((int)0x8015DC12);

        // The MSA app ID, the Microsoft account app ID in the game configuration, is not valid for sign-in.
        private const int InvalidAppConfiguration = unchecked((int)0x89245112);

        // The MSA app ID is neither 16 characters nor a GUID.
        private const int MalformedMsaAppId = unchecked((int)0x89245113);

        // The MSA app ID and the title ID are not the pair of the game's product.
        private const int InconsistentMsaAppIdAndTitleId = unchecked((int)0x89245114);

        // The game configuration has no MSA app ID.
        private const int NoMsaAppId = unchecked((int)0x89245115);

        /// <summary>The status of a failed add, from its HRESULT. The codes come from XGameErr.h of the GDK.</summary>
        private static PlatformStatus StatusOfFailedAdd(int hresult)
        {
            switch (hresult)
            {
                // The player can fix these in the Xbox app: sign in, or solve a problem of the account.
                case Gdk.HR.E_GAMEUSER_NO_DEFAULT_USER:
                case Gdk.HR.E_GAMEUSER_SIGNED_OUT:
                case Gdk.HR.E_GAMEUSER_RESOLVE_USER_ISSUE_REQUIRED:
                    return PlatformStatus.NotSignedIn;

                // The game configuration does not give the title an identity that XBOX services know.
                case Gdk.HR.E_GAMEUSER_NO_TITLE_ID:
                case Gdk.HR.E_GAMEUSER_UNKNOWN_GAME_IDENTITY:
                case Gdk.HR.E_GAMEUSER_NO_PACKAGE_IDENTITY:
                case InvalidAppConfiguration:
                case MalformedMsaAppId:
                case InconsistentMsaAppIdAndTitleId:
                case NoMsaAppId:
                    return PlatformStatus.NoPackageIdentity;

                // The sandbox code has two causes: the title is not allowed in the device's sandbox, or no user who
                // may use that sandbox is signed in. The code alone does not tell them apart, and each cause has
                // another fix. So it is a general failure, and the raw detail keeps its HRESULT for the log.
                case UserNotInSandbox:
                default:
                    return PlatformStatus.Failed;
            }
        }

        /// <summary>
        /// The gamertag of the user of the handle, as the game has read it: at the add, and again after each change
        /// that the system reports. Every player made from that user shares it, so all of them give the new name.
        /// </summary>
        private sealed class LiveGamertag : IAccountName
        {
            public LiveGamertag(string gamertag) => Current = gamertag;

            public string Current { get; private set; }

            /// <summary>
            /// Gives the name the gamertag that the game has just read. Only the update of the main thread calls it.
            /// </summary>
            public void Take(string gamertag) => Current = gamertag;
        }

        /// <summary>The GDK's answer to one add. The GDK gives it once, and the update reads it.</summary>
        /// <remarks>
        /// The GDK calls <see cref="Receive"/> on the main thread: in the host's dispatch, or inside the add when the
        /// add cannot start. The host stops the runtime only after that call, because the answer holds the host's
        /// record of the add. The call returns into native code, so it must not throw. It only keeps the answer,
        /// or it closes the user when nobody waits for the answer, and then it ends the record.
        /// </remarks>
        private sealed class AddAnswer
        {
            private readonly GdkCall _record;
            private bool _abandoned;

            public AddAnswer(GdkCall record) => _record = record;

            /// <summary>True once the GDK has answered.</summary>
            public bool HasArrived { get; private set; }

            /// <summary>The HRESULT of the add.</summary>
            public int Result { get; private set; }

            /// <summary>The user that the add gave, or null. The reader of the answer owns it.</summary>
            public Gdk.XUserHandle? User { get; private set; }

            /// <summary>Takes the answer of the GDK.</summary>
            public void Receive(int hresult, Gdk.XUserHandle? user)
            {
                if (_abandoned)
                {
                    Gdk.SDK.XUserCloseHandle(user);
                }
                else
                {
                    Result = hresult;
                    User = user;
                    HasArrived = true;
                }

                // Last: the add has ended, and nothing of it is left open that nobody owns.
                _record.End();
            }

            /// <summary>Nobody waits for this answer any more, so its user is closed, now or when it comes.</summary>
            public void Abandon()
            {
                _abandoned = true;
                Gdk.SDK.XUserCloseHandle(User);
                User = null;
            }
        }

        /// <summary>
        /// The change events of the device's users, from the GDK's callback until the main thread takes them.
        /// The callback can run on the thread of Unity's GDK package, so every member locks.
        /// </summary>
        private sealed class ChangeMailbox
        {
            private readonly object _gate = new object();
            private readonly Queue<(ulong User, Gdk.XUserChangeEvent Change)> _changes =
                new Queue<(ulong User, Gdk.XUserChangeEvent Change)>();
            private bool _closed;

            /// <summary>
            /// The callback of the registration. It returns into native code, so it must not throw.
            /// It only keeps the change, and after <see cref="Close"/> it keeps nothing.
            /// </summary>
            public void Receive(IntPtr context, Gdk.XUserLocalId user, Gdk.XUserChangeEvent change)
            {
                if (user is null)
                {
                    return;
                }

                lock (_gate)
                {
                    if (!_closed)
                    {
                        _changes.Enqueue((user.Value, change));
                    }
                }
            }

            /// <summary>Takes the oldest change, or returns false when none waits.</summary>
            public bool TryTake(out ulong user, out Gdk.XUserChangeEvent change)
            {
                lock (_gate)
                {
                    if (_changes.Count == 0)
                    {
                        user = 0;
                        change = default;
                        return false;
                    }

                    (user, change) = _changes.Dequeue();
                    return true;
                }
            }

            /// <summary>Drops the changes that wait.</summary>
            public void Clear()
            {
                lock (_gate)
                {
                    _changes.Clear();
                }
            }

            /// <summary>Drops the changes that wait, and keeps no later change.</summary>
            public void Close()
            {
                lock (_gate)
                {
                    _closed = true;
                    _changes.Clear();
                }
            }
        }

        /// <summary>
        /// The changes of the pairings of controllers with the device's users, from the GDK's callback until the
        /// main thread takes them. The callback runs on a thread of the process task queue, so every member locks.
        /// </summary>
        private sealed class PairingMailbox
        {
            private readonly object _gate = new object();
            private readonly Queue<(string Device, ulong OldUser, ulong NewUser)> _changes =
                new Queue<(string Device, ulong OldUser, ulong NewUser)>();
            private bool _closed;

            /// <summary>
            /// The callback of the registration. It returns into native code, so it must not throw.
            /// It only keeps the change, with the device ID as text, and after <see cref="Close"/> it keeps nothing.
            /// </summary>
            public void Receive(IntPtr context, ref Gdk.XUserDeviceAssociationChange change)
            {
                if (change?.DeviceId?.Value is not { } device)
                {
                    return;
                }

                var key = Convert.ToBase64String(device);
                var oldUser = change.OldUser?.Value ?? 0;
                var newUser = change.NewUser?.Value ?? 0;

                lock (_gate)
                {
                    if (!_closed)
                    {
                        _changes.Enqueue((key, oldUser, newUser));
                    }
                }
            }

            /// <summary>
            /// Takes the oldest change, or returns false when none waits. A local ID of 0 means no user.
            /// </summary>
            public bool TryTake(out string device, out ulong oldUser, out ulong newUser)
            {
                lock (_gate)
                {
                    if (_changes.Count == 0)
                    {
                        device = string.Empty;
                        oldUser = 0;
                        newUser = 0;
                        return false;
                    }

                    (device, oldUser, newUser) = _changes.Dequeue();
                    return true;
                }
            }

            /// <summary>Drops the changes that wait.</summary>
            public void Clear()
            {
                lock (_gate)
                {
                    _changes.Clear();
                }
            }

            /// <summary>Drops the changes that wait, and keeps no later change.</summary>
            public void Close()
            {
                lock (_gate)
                {
                    _closed = true;
                    _changes.Clear();
                }
            }
        }
#else
        // Without Unity's GDK support, the start of every add knows its result, so no add waits for an answer.
        private static PlatformResult? TakeAnswer() => null;
#endif
    }
}

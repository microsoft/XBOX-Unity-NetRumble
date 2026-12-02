// The player's XBOX saves: the GDK's save folder of the XBOX user, this game's subfolder, and three Godot-format saves.
// The folder and its binding follow Godot NetRumble game_save_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Storage;
#if MICROSOFT_GDK_SUPPORT
using Gdk = global::Unity.XGamingRuntime;
#endif

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// The player's XBOX saves, with <c>XGameSaveFiles</c>. It asks the GDK for the save folder of
    /// the XBOX user, keeps the saves in a subfolder of this game's own, and reads and writes them
    /// in Godot NetRumble's format.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The folder.</b> For each XBOX user, the GDK gives one save folder for the SCID of the
    /// game configuration, and it syncs that folder with the cloud. The call can show the
    /// system's window while it syncs. The tests run NetRumble for Unity as Godot NetRumble's
    /// title, so both games get the same folder for one user. So this class writes only in its
    /// subfolder <c>NetRumbleUnity</c>. It never writes in the folder itself, and never in Godot
    /// NetRumble's subfolder <c>NetRumble</c>.
    /// </para>
    /// <para>
    /// <b>The format.</b> <see cref="SaveFolder"/> keeps Godot's file names and format: two slots
    /// for each save, with a sequence and a SHA-256 (<see cref="SaveEnvelope"/>), and Godot's
    /// checks of each payload (<see cref="SavePayloads"/>). A read gives the payload of the newest
    /// intact record, and a write that fails leaves the previous save whole.
    /// </para>
    /// <para>
    /// <b>The binding.</b> <see cref="PrepareAsync"/> binds the saves to one
    /// <see cref="PlatformUser"/>, the player of one sign-in, who is the XBOX user of
    /// <see cref="XboxUsers"/>. Reads and writes work only while that binding holds and that XBOX
    /// user is there. Otherwise they end with Stale, so nothing reaches an account store that no
    /// player owns. <see cref="Release"/> ends the binding.
    /// </para>
    /// <para>
    /// <b>The handle of the XBOX user.</b> The folder call gets its own handle of the user, a
    /// duplicate, and it closes that handle when the GDK answers. So the call never reads a handle
    /// that <see cref="XboxUsers"/> has closed.
    /// </para>
    /// <para>
    /// <b>The calls that still run.</b> A release, a sign-out or a deadline ends the preparation at
    /// once, but its folder call goes on until the GDK answers, and it keeps its duplicate until
    /// then. So the saves keep every folder call that has not called back, apart from the
    /// preparation that waits for it, also a call that an earlier preparation left behind. Each
    /// call also holds a record of <see cref="GamingRuntimeHost"/>, which stops the Gaming Runtime
    /// only after every such call has called back and closed its duplicate.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Use this object on the main thread only. The folder call completes through
    /// the GDK task queue of <see cref="GamingRuntimeHost"/>, which runs every GDK callback on the
    /// main thread, and the callback only closes the duplicate and keeps the answer.
    /// <see cref="Update"/> makes the subfolder and ends the preparation, so a task ends only from
    /// the update. It starts no GDK call while the Gaming Runtime does not run. Reads and writes are
    /// short file calls on the main thread, as in Godot.
    /// </para>
    /// <para>
    /// Only a build with "Build for Microsoft GDK" on compiles the GDK calls. In every other build,
    /// and while the Gaming Runtime does not run, a preparation ends with Failed.
    /// </para>
    /// <para>
    /// <b>What it tells.</b> It writes no log line. It tells the start-up how each preparation of the
    /// folder ended (<see cref="FolderEnded"/>), how each read and write ended (<see cref="FileEnded"/>),
    /// each release that ended something (<see cref="Released"/>), and the end of the saves
    /// (<see cref="ShutDown"/>), and the start-up writes the outcome lines. These reports hold fixed
    /// names, statuses and codes: never a path, because the path of the save folder holds the
    /// player's IDs, and never the content of a save.
    /// </para>
    /// </remarks>
    public sealed class XboxGameSaves : IGameSaveService
    {
        /// <summary>The subfolder of the save folder that holds this game's saves.</summary>
        public const string FolderName = "NetRumbleUnity";

        // Godot NetRumble's subfolder of the same save folder.
        // This class only looks whether it is there, for the outcome line.
        private const string GodotFolderName = "NetRumble";

        private const string NotAvailableText = "Your XBOX saves are not available.";

        private const string SyncFailedText = "Could not synchronize your XBOX saves.";

        private const string FolderFailedText = "Could not open your XBOX save folder.";

        private readonly GamingRuntimeHost _runtime;
        private readonly XboxUsers _xboxUsers;
        private readonly string? _scid;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly Queue<TaskCompletionSource<SaveResult>> _abandoned =
            new Queue<TaskCompletionSource<SaveResult>>();
        private TaskCompletionSource<SaveResult>? _preparation;
        private PlatformUser? _preparingUser;

        // The result of the running preparation when it is known without an answer of the GDK.
        private SaveResult? _knownResult;
        private PlatformUser? _boundUser;
        private SaveFolder? _folder;
        private bool _shutDown;

        // What the running preparation found so far, for its report:
        // the step that failed, the HRESULT, and Godot's subfolder.
        private SaveFolderProblem _problem;
        private int _problemCode;
        private bool? _godotFolderFound;
#if MICROSOFT_GDK_SUPPORT
        // The folder call whose answer the running preparation waits for, or null.
        private FolderCall? _preparationCall;

        // Every folder call that has not called back, with the call of the running preparation and
        // the calls that releases left behind. The update forgets the calls that have called back.
        private readonly List<FolderCall> _folderCalls = new List<FolderCall>();
#endif

        /// <param name="runtime">The host of the Gaming Runtime.
        /// The folder call needs the runtime, and it completes through the host's task queue.</param>
        /// <param name="xboxUsers">The XBOX user, whose save folder this is.</param>
        /// <param name="scid">The SCID of the game configuration,
        /// or null when the configuration names none. Then no folder opens.</param>
        public XboxGameSaves(GamingRuntimeHost runtime, XboxUsers xboxUsers, string? scid)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            _xboxUsers = xboxUsers ?? throw new ArgumentNullException(nameof(xboxUsers));
            _scid = string.IsNullOrWhiteSpace(scid) ? null : scid;
        }

        /// <summary>
        /// A preparation of the save folder ended: once for each preparation,
        /// from <see cref="Update"/>, or from <see cref="Shutdown"/> at the end.
        /// Only the start-up listens, for its outcome line, so a handler only records the end.
        /// </summary>
        public event Action<SaveFolderEnd>? FolderEnded;

        /// <summary>A read or a write of a save ended, with its status. A handler only records the end.</summary>
        public event Action<SaveFileEnd>? FileEnded;

        /// <summary>A release ended a binding or a preparation that ran.</summary>
        public event Action? Released;

        /// <summary>
        /// The saves have ended at the end of the game, with the number of folder
        /// calls that have not called back. Each one keeps its own handle of the XBOX
        /// user until the GDK answers, and the Gaming Runtime stops only after that.
        /// </summary>
        public event Action<int>? ShutDown;

        /// <summary>
        /// True when the saves are bound to <paramref name="user"/>, and that player is still the
        /// XBOX user, so that reads and writes reach the player's saves.
        /// </summary>
        public bool IsReadyFor(PlatformUser user)
        {
            _thread.Verify();
            return user is not null && ReferenceEquals(BoundUser(), user);
        }

        /// <inheritdoc />
        /// <remarks>
        /// It ends with Failed when the Gaming Runtime does not run, when the game configuration names
        /// no SCID, when <paramref name="user"/> is not the XBOX user of <see cref="XboxUsers"/>, when
        /// the GDK gives no folder, or when the subfolder cannot be made. It ends with Stale when the
        /// XBOX user leaves while the GDK works. After <see cref="Shutdown"/>, it ends with Stale at once.
        /// </remarks>
        public Task<SaveResult> PrepareAsync(PlatformUser user)
        {
            _thread.Verify();

            if (user is null)
            {
                throw new ArgumentNullException(nameof(user));
            }

            // No update follows the shutdown, so a preparation would never end.
            if (_shutDown)
            {
                return Task.FromResult(SaveResult.PreparationAbandoned());
            }

            if (_preparation is null)
            {
                // The preparation counts as running only after its start has returned,
                // so a start that throws leaves none behind.
                ForgetProblem();
                var knownResult = IsReadyFor(user) ? SaveResult.Ok() : Start(user);
                _preparingUser = user;
                _preparation = new TaskCompletionSource<SaveResult>();
                _knownResult = knownResult;
                return _preparation.Task;
            }

            if (ReferenceEquals(_preparingUser, user))
            {
                return _preparation.Task;
            }

            var refused = new TaskCompletionSource<SaveResult>();
            _abandoned.Enqueue(refused);
            return refused.Task;
        }

        /// <inheritdoc />
        public SaveResult Read(SaveFile file)
        {
            _thread.Verify();
            var result = BoundUser() is null || _folder is null ? SaveResult.NoLongerReady() : _folder.Read(file);
            FileEnded?.Invoke(new SaveFileEnd(SaveAccess.Read, file, result.Status));
            return result;
        }

        /// <inheritdoc />
        public SaveResult Write(SaveFile file, ReadOnlySpan<byte> payload)
        {
            _thread.Verify();
            var result = BoundUser() is null || _folder is null
                ? SaveResult.NoLongerReady()
                : _folder.Write(file, payload);
            FileEnded?.Invoke(new SaveFileEnd(SaveAccess.Write, file, result.Status));
            return result;
        }

        /// <inheritdoc />
        /// <remarks>
        /// It ends the preparation at once. A folder call that still runs goes on: the saves keep it,
        /// its answer is dropped, and it closes its own handle of the XBOX user when the GDK answers.
        /// </remarks>
        public void Release()
        {
            _thread.Verify();
            var heldSomething = _boundUser is not null || _preparation is not null;
            Unbind();
            StopPreparation();

            if (heldSomething)
            {
                Released?.Invoke();
            }
        }

        /// <summary>
        /// Ends the preparation when its result is known: it makes the subfolder, binds the saves,
        /// and ends the task. It also forgets the folder calls that have called back. Call it once a
        /// frame on the main thread, after the host has run the GDK callbacks of the frame.
        /// </summary>
        public void Update()
        {
            _thread.Verify();
            EndAbandonedPreparations();
            ForgetEndedFolderCalls();

            if (_preparation is null)
            {
                return;
            }

            var result = _knownResult ?? TakeAnswer();

            if (result is not { } ended)
            {
                return;
            }

            // The preparation ends before its task does,
            // so a call from a continuation of the task sees no running preparation.
            var preparation = _preparation;
            _preparation = null;
            _preparingUser = null;
            _knownResult = null;
            FolderEnded?.Invoke(new SaveFolderEnd(OutcomeOf(ended.Status), _problem, _problemCode, _godotFolderFound));
            preparation.SetResult(ended);
        }

        /// <summary>
        /// The last update of the saves, when the game ends. It releases the saves, and every
        /// preparation that waits ends with Stale at once, because no update follows. From then on,
        /// a preparation ends with Stale at once. A folder call that still runs keeps its duplicate
        /// handle and the host's record until the GDK answers, so the Gaming Runtime stops only after
        /// that. A second call does nothing.
        /// </summary>
        public void Shutdown()
        {
            _thread.Verify();

            if (_shutDown)
            {
                return;
            }

            _shutDown = true;
            Release();
            EndAbandonedPreparations();
            ShutDown?.Invoke(CountRunningFolderCalls());
        }

        /// <summary>
        /// Starts the preparation for <paramref name="user"/>.
        /// Returns its result when it is known now, or null while the GDK works.
        /// </summary>
        private SaveResult? Start(PlatformUser user)
        {
            // A new preparation unbinds the saves at once, so no read or write reaches the saves of the player before.
            Unbind();

            // Every GDK call needs the Gaming Runtime, and the folder call completes through the host's task queue.
            if (!_runtime.IsRunning)
            {
                return Fail(
                    SaveFolderProblem.RuntimeNotRunning,
                    NotAvailableText,
                    "The Xbox Gaming Runtime does not run, so the XBOX saves cannot open.");
            }

            var scid = _scid;

            if (scid is null)
            {
                return Fail(
                    SaveFolderProblem.NoScid,
                    NotAvailableText,
                    "The game configuration names no SCID, so the XBOX saves have no folder.");
            }

            if (!IsXboxUser(user))
            {
                return Fail(
                    SaveFolderProblem.NotXboxUser,
                    NotAvailableText,
                    "The player of the saves is not the XBOX user who is signed in.");
            }

#if MICROSOFT_GDK_SUPPORT
            return StartFolderCall(scid);
#else
            // A build without Unity's GDK support never runs the Gaming Runtime,
            // so the check above has ended the preparation.
            return Fail(
                SaveFolderProblem.NoGdkSupport,
                NotAvailableText,
                "This build was made without Unity's GDK support (MICROSOFT_GDK_SUPPORT).");
#endif
        }

        /// <summary>Makes the subfolder in the folder that the GDK gave, and binds the saves to the player.</summary>
        private SaveResult Bind(PlatformUser user, string? root)
        {
            if (root is null || root.Length == 0 || !Path.IsPathRooted(root))
            {
                return Fail(
                    SaveFolderProblem.NoFolder,
                    FolderFailedText,
                    "XGameSaveFilesGetFolderWithUiAsync gave no absolute folder.");
            }

            string path;

            try
            {
                path = Path.Combine(root, FolderName);

                // The GDK has made its folder, so this makes only the subfolder.
                Directory.CreateDirectory(path);
            }
            catch (IOException exception)
            {
                return Fail(
                    SaveFolderProblem.Subfolder,
                    FolderFailedText,
                    $"The subfolder {FolderName} could not be made ({exception.GetType().Name}).");
            }
            catch (UnauthorizedAccessException exception)
            {
                return Fail(
                    SaveFolderProblem.Subfolder,
                    FolderFailedText,
                    $"The subfolder {FolderName} could not be made ({exception.GetType().Name}).");
            }
            catch (ArgumentException exception)
            {
                return Fail(
                    SaveFolderProblem.Subfolder,
                    FolderFailedText,
                    $"The subfolder {FolderName} could not be made ({exception.GetType().Name}).");
            }

            _boundUser = user;
            _folder = new SaveFolder(path);

            // Only whether Godot NetRumble's subfolder is there: this game never writes in it.
            _godotFolderFound = Directory.Exists(Path.Combine(root, GodotFolderName));
            return SaveResult.Ok();
        }

        /// <summary>
        /// A failed result of the running preparation, with the step that failed and the HRESULT for its report.
        /// </summary>
        private SaveResult Fail(SaveFolderProblem problem, string reason, string diagnostics, int code = 0)
        {
            _problem = problem;
            _problemCode = code;
            return SaveResult.Failed(reason, diagnostics);
        }

        private void ForgetProblem()
        {
            _problem = SaveFolderProblem.None;
            _problemCode = 0;
            _godotFolderFound = null;
        }

        private static SaveFolderOutcome OutcomeOf(SaveStatus status) => status switch
        {
            SaveStatus.Ok => SaveFolderOutcome.Ready,
            SaveStatus.Stale => SaveFolderOutcome.Abandoned,
            _ => SaveFolderOutcome.Failed,
        };

        /// <summary>
        /// The player whom the saves are bound to, while that player is still the XBOX user. Null otherwise.
        /// </summary>
        private PlatformUser? BoundUser() => _boundUser is { } user && IsXboxUser(user) ? user : null;

        /// <summary>
        /// True when <paramref name="user"/> has the XBOX user ID of the XBOX user of <see cref="XboxUsers"/>.
        /// </summary>
        private bool IsXboxUser(PlatformUser user)
            => _xboxUsers.CurrentUser is { } xboxUser
                && string.Equals(xboxUser.XboxUserId, user.XboxUserId, StringComparison.Ordinal);

        private void Unbind()
        {
            _boundUser = null;
            _folder = null;
        }

        /// <summary>
        /// Stops the preparation that runs, if any.
        /// Its task ends with Stale at the next update. Its folder call goes on.
        /// </summary>
        private void StopPreparation()
        {
            if (_preparation is null)
            {
                return;
            }

            _abandoned.Enqueue(_preparation);
            _preparation = null;
            _preparingUser = null;
            _knownResult = null;
#if MICROSOFT_GDK_SUPPORT
            // The saves keep the call in their list of folder calls until it calls back: only its answer is dropped.
            _preparationCall?.Abandon();
            _preparationCall = null;
#endif
        }

        private void EndAbandonedPreparations()
        {
            while (_abandoned.Count > 0)
            {
                FolderEnded?.Invoke(new SaveFolderEnd(SaveFolderOutcome.Abandoned, SaveFolderProblem.None, 0, null));
                _abandoned.Dequeue().SetResult(SaveResult.PreparationAbandoned());
            }
        }

        /// <summary>
        /// Forgets the folder calls that have called back. They have closed their duplicates and ended their records.
        /// </summary>
        private void ForgetEndedFolderCalls()
        {
#if MICROSOFT_GDK_SUPPORT
            _folderCalls.RemoveAll(call => call.HasEnded);
#endif
        }

        /// <summary>
        /// The number of folder calls that have not called back. Their callbacks close their duplicates later.
        /// </summary>
        private int CountRunningFolderCalls()
        {
#if MICROSOFT_GDK_SUPPORT
            ForgetEndedFolderCalls();
            return _folderCalls.Count;
#else
            return 0;
#endif
        }

#if MICROSOFT_GDK_SUPPORT
        /// <summary>
        /// Starts the folder call with a duplicate of the XBOX user's handle.
        /// Returns its result when it is known now, or null.
        /// </summary>
        private SaveResult? StartFolderCall(string scid)
        {
            if (_xboxUsers.UserHandle is not { } user)
            {
                return Fail(
                    SaveFolderProblem.NoUserHandle,
                    NotAvailableText,
                    "XboxUsers has no handle for its XBOX user.");
            }

            // The call gets its own handle of the user, so it never reads a handle that XboxUsers has closed.
            int duplicated = Gdk.SDK.XUserDuplicateHandle(user, out var callUser);

            if (Gdk.HR.FAILED(duplicated))
            {
                Gdk.SDK.XUserCloseHandle(callUser);
                return Fail(
                    SaveFolderProblem.DuplicateHandle,
                    SyncFailedText,
                    GdkCallText.Describe("XUserDuplicateHandle", duplicated),
                    duplicated);
            }

            // The saves and the host both keep the call from now until its callback has closed the duplicate.
            var call = new FolderCall(callUser, _runtime.BeginCall());
            _folderCalls.Add(call);

            // When the call cannot start, Unity's GDK package calls back
            // at once with the failure, so the call holds every outcome.
            _ = Gdk.SDK.XGameSaveFilesGetFolderWithUiAsync(callUser, scid, call.Receive);
            _preparationCall = call;
            return null;
        }

        /// <summary>The result of the preparation once the GDK has answered, or null while it works.</summary>
        private SaveResult? TakeAnswer()
        {
            var call = _preparationCall;

            if (call is null || !call.HasAnswer)
            {
                return null;
            }

            _preparationCall = null;

            if (Gdk.HR.FAILED(call.Result))
            {
                return Fail(
                    SaveFolderProblem.FolderCall,
                    SyncFailedText,
                    GdkCallText.Describe("XGameSaveFilesGetFolderWithUiAsync", call.Result),
                    call.Result);
            }

            // The XBOX user can have left while the GDK worked. Then the folder belongs to nobody who plays.
            if (_preparingUser is not { } user || !IsXboxUser(user))
            {
                return SaveResult.PreparationAbandoned();
            }

            return Bind(user, call.Folder);
        }

        /// <summary>
        /// One folder call, from its start until the GDK has called back. It owns the call's duplicate
        /// handle of the XBOX user and the host's record of the call, and it keeps the answer for the
        /// preparation that still waits for it.
        /// </summary>
        /// <remarks>
        /// The GDK calls <see cref="Receive"/> on the main thread: in the host's dispatch, or inside the
        /// call when the call cannot start. The host stops the Gaming Runtime only after that call. The
        /// call returns into native code, so it must not throw. It closes the duplicate, keeps the
        /// answer when a preparation waits for it, and then ends the record.
        /// </remarks>
        private sealed class FolderCall
        {
            private readonly GdkCall _record;
            private Gdk.XUserHandle? _user;
            private bool _abandoned;

            public FolderCall(Gdk.XUserHandle user, GdkCall record)
            {
                _user = user;
                _record = record;
            }

            /// <summary>True once the GDK has called back. The duplicate handle is closed then.</summary>
            public bool HasEnded => _record.HasEnded;

            /// <summary>True once the GDK has answered, and a preparation still waits for the answer.</summary>
            public bool HasAnswer { get; private set; }

            /// <summary>The HRESULT of the call.</summary>
            public int Result { get; private set; }

            /// <summary>The save folder that the call gave, or null.</summary>
            public string? Folder { get; private set; }

            /// <summary>Takes the answer of the GDK.</summary>
            public void Receive(int hresult, string? folder)
            {
                // The call has ended, so its handle of the user closes now, also when nobody waits for the answer.
                var user = _user;
                _user = null;
                Gdk.SDK.XUserCloseHandle(user);

                if (!_abandoned)
                {
                    Result = hresult;
                    Folder = folder;
                    HasAnswer = true;
                }

                // Last: nothing of the call is left open, so the host may stop the runtime.
                _record.End();
            }

            /// <summary>
            /// No preparation waits for this answer any more. The duplicate still closes when the GDK answers.
            /// </summary>
            public void Abandon() => _abandoned = true;
        }
#else
        // Without Unity's GDK support, the start of every preparation knows its result, so none waits for an answer.
        private static SaveResult? TakeAnswer() => null;
#endif
    }
}

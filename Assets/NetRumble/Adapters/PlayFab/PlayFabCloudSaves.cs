// NetRumble's cloud copy of the saves over the PlayFab adapter's player data: one key for each save, as Base64.
// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Platform.PlayFab/PlayFabGameSaveService.cs
// at ff49202 (MIT).
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.CloudSaves;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.PlayFab.SignIn;
using NetRumble.Adapters.Xbox;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Networking;
using NetRumble.Platform.Storage;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>How the start of the cloud copy of the saves ended.</summary>
    /// <remarks>Zero is not an outcome, so an unset value never reads as one.</remarks>
    public enum CloudSaveStartOutcome : byte
    {
        /// <summary>The cloud copy runs.</summary>
        Worked = 1,

        /// <summary>
        /// NetRumble's settings asset turns <c>KitFeatures.PlayerData</c> off,
        /// the default, so the game keeps no cloud copy.
        /// </summary>
        Off = 2,

        /// <summary>The PlayFab adapter or its sign-in does not run, so the game keeps no cloud copy in this
        /// session.</summary>
        Unavailable = 3,

        /// <summary>
        /// The PlayFab adapter refused the start of its player data, so the game keeps no cloud copy in this session.
        /// </summary>
        Failed = 4,
    }

    /// <summary>
    /// How the start of the cloud copy ended, for its outcome line:
    /// the outcome, and the status and the codes of a failure.
    /// </summary>
    public readonly struct CloudSaveStart
    {
        private CloudSaveStart(CloudSaveStartOutcome outcome, PlatformStatus status, string? kitError, int code)
        {
            Outcome = outcome;
            Status = status;
            KitError = kitError;
            Code = code;
        }

        /// <summary>How the start ended.</summary>
        public CloudSaveStartOutcome Outcome { get; }

        /// <summary>The status of a failed start; Ok otherwise.</summary>
        public PlatformStatus Status { get; }

        /// <summary>The name of the PlayFab adapter's error code of a failed start, or null.</summary>
        public string? KitError { get; }

        /// <summary>The HRESULT of the PlayFab adapter's failed call, or 0.</summary>
        public int Code { get; }

        internal static CloudSaveStart Of(CloudSaveStartOutcome outcome)
            => new CloudSaveStart(outcome, PlatformStatus.Ok, null, 0);

        internal static CloudSaveStart Failure(PlatformStatus status, KitResult kit)
            => new CloudSaveStart(CloudSaveStartOutcome.Failed, status, KitResults.ErrorName(kit), kit.HResult);
    }

    /// <summary>The kind of one request of the cloud copy.</summary>
    /// <remarks>Zero is not a kind, so an unset value never reads as one.</remarks>
    public enum CloudSaveAccess : byte
    {
        /// <summary>A read of the copy.</summary>
        Read = 1,

        /// <summary>A write of the copy.</summary>
        Write = 2,
    }

    /// <summary>
    /// Why the cloud copy ended a request without an answer of PlayFab, or with an answer that it cannot use.
    /// </summary>
    public enum CloudSaveProblem : byte
    {
        /// <summary>No such reason.</summary>
        None = 0,

        /// <summary>The payload of a write is larger than the copy holds, so nothing of it reached PlayFab.</summary>
        TooLarge = 1,

        /// <summary>
        /// The value that PlayFab gave is not Base64, so the game did not write it: something else wrote the key.
        /// </summary>
        NotBase64 = 2,
    }

    /// <summary>
    /// How one request of the cloud copy ended, for the outcome lines: its kind, its save, its status,
    /// whether a read found a copy, its size, and the PlayFab adapter's code. It never holds a key or a payload.
    /// </summary>
    public readonly struct CloudSaveEnd
    {
        private CloudSaveEnd(
            CloudSaveAccess access,
            SaveFile file,
            PlatformStatus status,
            bool found,
            int bytes,
            CloudSaveProblem problem,
            string? kitError,
            int code)
        {
            Access = access;
            File = file;
            Status = status;
            Found = found;
            Bytes = bytes;
            Problem = problem;
            KitError = kitError;
            Code = code;
        }

        /// <summary>A read or a write.</summary>
        public CloudSaveAccess Access { get; }

        /// <summary>The save whose copy the request read or wrote.</summary>
        public SaveFile File { get; }

        /// <summary>Ok for a request that worked; the status of the failure otherwise.</summary>
        public PlatformStatus Status { get; }

        /// <summary>True for a read that found a copy.</summary>
        public bool Found { get; }

        /// <summary>The bytes of the payload: of a write, or of the copy that a read found.</summary>
        public int Bytes { get; }

        /// <summary>Why the adapter itself ended the request, or <see cref="CloudSaveProblem.None"/>.</summary>
        public CloudSaveProblem Problem { get; }

        /// <summary>The name of the PlayFab adapter's error code of a call that failed, or null.</summary>
        public string? KitError { get; }

        /// <summary>The HRESULT of the PlayFab adapter's call that failed, or 0.</summary>
        public int Code { get; }

        // A request that worked: a write, or a read that found a copy or none.
        internal static CloudSaveEnd Worked(CloudSaveAccess access, SaveFile file, bool found, int bytes)
            => new CloudSaveEnd(access, file, PlatformStatus.Ok, found, bytes, CloudSaveProblem.None, null, 0);

        // A request that failed: its status, the reason when the adapter
        // itself ended it, the size of a write, and the PlayFab adapter's code.
        internal static CloudSaveEnd Failure(
            CloudSaveAccess access,
            SaveFile file,
            PlatformStatus status,
            CloudSaveProblem problem,
            int bytes,
            KitResult kit)
            => new CloudSaveEnd(
                access,
                file,
                status,
                false,
                bytes,
                problem,
                KitResults.ErrorName(kit),
                kit.Failed ? kit.HResult : 0);
    }

    /// <summary>
    /// NetRumble's cloud copy of the player's saves (<see cref="ICloudSaves"/>) over
    /// the PlayFab adapter's player data (<see cref="PlayerUserData"/>): the signed-in player's
    /// PlayFab user data, one key for each save, with the bytes of the save as Base64.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The keys.</b> Each save has the key of the game's own subfolder of the XBOX saves and the file
    /// name of the save, for example <c>NetRumbleUnity.profile.json</c>. The tests run NetRumble for Unity
    /// as Godot NetRumble's title, so the copy stays apart from any data of the other games in that title,
    /// as the XBOX saves do. PlayFab keeps the keys as private: only the player reads them.
    /// </para>
    /// <para>
    /// <b>The size.</b> The PlayFab adapter takes a value of at most <see cref="PlayerUserData.MaxValueLength"/>
    /// characters, MonoGame NetRumble's limit of a user data value. Base64 makes 4 characters of 3 bytes,
    /// so a copy holds at most <see cref="MaxPayloadBytes"/> bytes, 750, as MonoGame's <c>MaxCloudBytes</c>.
    /// A larger write ends at once with Failed and <see cref="CloudSaveProblem.TooLarge"/>, before any call,
    /// so PlayFab never answers it with a bare refusal. Base64 rather than the text of the save,
    /// as in MonoGame: the copy keeps the bytes of the save exactly, and the SDK takes only ASCII.
    /// </para>
    /// <para>
    /// <b>A read.</b> A key that the player never wrote is no failure: the answer is Ok with no bytes, as for a
    /// first run. A value that is not Base64 ends the read with Failed and <see cref="CloudSaveProblem.NotBase64"/>,
    /// as in MonoGame: something else wrote the key, and treating it as no copy would hide that.
    /// </para>
    /// <para>
    /// <b>One request at a time.</b> The requests run in their order, and each gets exactly one answer,
    /// from <see cref="Update"/>. Each request belongs to the PlayFab entity of the player when it came.
    /// Before its call, a request checks that the player is still signed in to PlayFab with that entity,
    /// and that the device is not surely offline. It never starts a PlayFab sign-in. A sign-out or a new sign-in
    /// ends the call that runs with Canceled, because the PlayFab adapter cancels the operations of the earlier
    /// session.
    /// </para>
    /// <para>
    /// <see cref="Ended"/> gives each end for the outcome lines: fixed names, counts,
    /// a status and codes, never a key or a payload. Use the copy on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class PlayFabCloudSaves : ICloudSaves, IDisposable
    {
        // The bytes of the longest value that the PlayFab adapter takes,
        // once Base64 makes 4 characters of each 3 bytes: 750 for 1,000 characters.
        private const int MaxBytes = PlayerUserData.MaxValueLength / 4 * 3;

        private readonly PlayerUserData _playerData;
        private readonly PlayerSignIn _signIn;
        private readonly IOnlineSignIn _onlineSignIn;
        private readonly IConnectivity _connectivity;
        private readonly UserDataValue _value = new UserDataValue();
        private readonly byte[] _decoded = new byte[MaxBytes];
        private readonly Queue<Request> _waiting = new Queue<Request>();
        private long _lastRequest;
        private Request _current;
        private bool _hasCurrent;
        private OperationHandle _operation;
        private bool _disposed;

        private PlayFabCloudSaves(
            PlayerUserData playerData,
            PlayerSignIn signIn,
            IOnlineSignIn onlineSignIn,
            IConnectivity connectivity)
        {
            _playerData = playerData;
            _signIn = signIn;
            _onlineSignIn = onlineSignIn;
            _connectivity = connectivity;
        }

        /// <inheritdoc />
        public event Action<RequestId, CloudSaveResult>? Completed;

        /// <summary>
        /// A request ended, for the outcome lines: its kind, its save,
        /// its status and its codes, never a key or a payload.
        /// </summary>
        public event Action<CloudSaveEnd>? Ended;

        /// <inheritdoc />
        public int MaxPayloadBytes => MaxBytes;

        /// <summary>
        /// Starts the PlayFab adapter's player data for the cloud copy, after the PlayFab adapter and its sign-in,
        /// when NetRumble's settings asset turns <c>KitFeatures.PlayerData</c> on.
        /// </summary>
        /// <param name="playFab">The host of the PlayFab adapter, after its start.</param>
        /// <param name="onlineSignIn">The player's sign-in to PlayFab,
        /// which each request needs, and which the copy never starts.</param>
        /// <param name="connectivity">The device's connection.</param>
        /// <param name="cloudSaves">The cloud copy, or null when it did not start.</param>
        /// <returns>
        /// How the start ended. Off, with no error of the PlayFab adapter,
        /// when the settings asset turns the feature off, which is the default.
        /// </returns>
        public static CloudSaveStart Start(
            PlayFabRuntimeHost playFab,
            IOnlineSignIn onlineSignIn,
            IConnectivity connectivity,
            out PlayFabCloudSaves? cloudSaves)
        {
            _ = playFab ?? throw new ArgumentNullException(nameof(playFab));
            _ = onlineSignIn ?? throw new ArgumentNullException(nameof(onlineSignIn));
            _ = connectivity ?? throw new ArgumentNullException(nameof(connectivity));
            cloudSaves = null;

            if (playFab.Runtime is not { } runtime || playFab.SignIn is not { } signIn)
            {
                return CloudSaveStart.Of(CloudSaveStartOutcome.Unavailable);
            }

            // The selection of the cloud copy is the flag of the settings asset,
            // so the PlayFab adapter's own check writes no error when it is off.
            if (!runtime.Configuration.IsEnabled(KitFeatures.PlayerData))
            {
                return CloudSaveStart.Of(CloudSaveStartOutcome.Off);
            }

            var created = PlayerUserData.Create(
                runtime,
                signIn,
                TimeSpan.FromSeconds(PlayerUserData.DefaultOperationTimeoutSeconds),
                out var playerData);

            if (created.Failed)
            {
                return CloudSaveStart.Failure(KitResults.ToPlatform("PlayerUserData.Create", created).Status, created);
            }

            cloudSaves = new PlayFabCloudSaves(playerData, signIn, onlineSignIn, connectivity);
            return CloudSaveStart.Of(CloudSaveStartOutcome.Worked);
        }

        /// <inheritdoc />
        public RequestId Read(SaveFile file) => Enqueue(CloudSaveAccess.Read, file, null, 0);

        /// <inheritdoc />
        /// <remarks>
        /// The Base64 text is made now, so the request keeps its own copy of the bytes.
        /// A payload that is too large keeps none.
        /// </remarks>
        public RequestId Write(SaveFile file, ReadOnlySpan<byte> payload)
        {
            var text = payload.Length <= MaxBytes ? Convert.ToBase64String(payload) : null;
            return Enqueue(CloudSaveAccess.Write, file, text, payload.Length);
        }

        /// <summary>
        /// Takes the answer of the request that runs, and starts the next one when it has ended.
        /// Call it once a frame on the main thread, after the PlayFab adapter's pump and the sign-in services.
        /// </summary>
        public void Update()
        {
            if (_disposed)
            {
                return;
            }

            if (_hasCurrent)
            {
                if (!_operation.TryGetResult(out var result))
                {
                    return;
                }

                _ = _operation.Release();
                _operation = default;
                EndCurrent(result);
            }

            while (!_hasCurrent && _waiting.Count > 0)
            {
                StartNext();
            }
        }

        /// <summary>
        /// The end of the game: the call that runs goes on in PlayFab,
        /// and its answer is dropped. A second call does nothing.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _waiting.Clear();
            _hasCurrent = false;

            if (_operation != default)
            {
                _ = _operation.Release();
                _operation = default;
            }
        }

        // The key of a save: the game's own subfolder of the XBOX saves and the file name of the save.
        private static string KeyOf(SaveFile file) => XboxGameSaves.FolderName + "." + SaveFiles.FileName(file);

        private static string CallOf(CloudSaveAccess access)
            => access == CloudSaveAccess.Read ? "PlayerUserData.Read" : "PlayerUserData.Write";

        private RequestId Enqueue(CloudSaveAccess access, SaveFile file, string? text, int bytes)
        {
            // The key first, so a value that names no save fails here, at the call.
            var key = KeyOf(file);
            _lastRequest++;
            var id = new RequestId(_lastRequest);

            if (!_disposed)
            {
                _waiting.Enqueue(new Request(id, access, file, key, _signIn.EntityId, text, bytes));
            }

            return id;
        }

        // The checks of the request, then the call of the PlayFab adapter. A request that cannot start gets its answer
        // at once.
        private void StartNext()
        {
            var request = _waiting.Dequeue();

            if (request.Access == CloudSaveAccess.Write && request.Text is null)
            {
                Answer(request, PlatformStatus.Failed, CloudSaveProblem.TooLarge, default);
                return;
            }

            if (_onlineSignIn.State != OnlineSignInState.SignedIn)
            {
                Answer(request, PlatformStatus.NotSignedIn, CloudSaveProblem.None, default);
                return;
            }

            if (request.Owner.IsEmpty || request.Owner != _signIn.EntityId)
            {
                Answer(request, PlatformStatus.Canceled, CloudSaveProblem.None, default);
                return;
            }

            if (_connectivity.IsSurelyOffline)
            {
                Answer(request, PlatformStatus.NetworkFailure, CloudSaveProblem.None, default);
                return;
            }

            OperationHandle operation;
            var started = request.Access == CloudSaveAccess.Read
                ? _playerData.Read(request.Key, _value, out operation)
                : _playerData.Write(request.Key, request.Text!, out operation);

            if (started.Failed)
            {
                Answer(
                    request,
                    KitResults.ToPlatform(CallOf(request.Access), started).Status,
                    CloudSaveProblem.None,
                    started);
                return;
            }

            _current = request;
            _hasCurrent = true;
            _operation = operation;
        }

        private void EndCurrent(KitResult result)
        {
            var request = _current;
            _current = default;
            _hasCurrent = false;

            if (result.Failed)
            {
                Answer(
                    request,
                    KitResults.ToPlatform(CallOf(request.Access), result).Status,
                    CloudSaveProblem.None,
                    result);
                return;
            }

            if (request.Access == CloudSaveAccess.Write)
            {
                End(
                    request,
                    CloudSaveResult.Ok(),
                    CloudSaveEnd.Worked(request.Access, request.File, false, request.Bytes));
                return;
            }

            // A key that the player never wrote, or an empty value, is no copy: a first run, as in the XBOX saves.
            if (!_value.Exists || _value.Length == 0)
            {
                End(request, CloudSaveResult.Ok(), CloudSaveEnd.Worked(request.Access, request.File, false, 0));
                return;
            }

            if (!Convert.TryFromBase64Chars(_value.Text, _decoded, out var bytes))
            {
                Answer(request, PlatformStatus.Failed, CloudSaveProblem.NotBase64, default);
                return;
            }

            var found = CloudSaveResult.Found(new ReadOnlySpan<byte>(_decoded, 0, bytes));
            End(request, found, CloudSaveEnd.Worked(request.Access, request.File, true, bytes));
        }

        // A request that ended without success: its status,
        // the reason when the adapter itself ended it, and the PlayFab adapter's code.
        private void Answer(Request request, PlatformStatus status, CloudSaveProblem problem, KitResult kit)
        {
            var failed = CloudSaveResult.Failed(status);
            var bytes = request.Access == CloudSaveAccess.Write ? request.Bytes : 0;
            End(
                request,
                failed,
                CloudSaveEnd.Failure(request.Access, request.File, failed.Status, problem, bytes, kit));
        }

        private void End(Request request, CloudSaveResult result, CloudSaveEnd end)
        {
            Ended?.Invoke(end);
            Completed?.Invoke(request.Id, result);
        }

        private readonly struct Request
        {
            public Request(
                RequestId id,
                CloudSaveAccess access,
                SaveFile file,
                string key,
                EntityId owner,
                string? text,
                int bytes)
            {
                Id = id;
                Access = access;
                File = file;
                Key = key;
                Owner = owner;
                Text = text;
                Bytes = bytes;
            }

            public RequestId Id { get; }

            public CloudSaveAccess Access { get; }

            public SaveFile File { get; }

            // The PlayFab user data key of the save.
            public string Key { get; }

            // The player's PlayFab entity when the request came.
            public EntityId Owner { get; }

            // The Base64 text of a write, or null for a read and for a payload that is too large.
            public string? Text { get; }

            // The size of the payload of a write.
            public int Bytes { get; }
        }
    }
}

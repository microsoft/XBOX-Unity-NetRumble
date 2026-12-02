// The cloud copy of the player's settings, history and achievement counters: read at sign-in, updated on each write.
// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Game/Profile/CloudSettingsSync.cs
// at ff49202 (MIT).
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Storage;

namespace NetRumble.Game.Profile
{
    /// <summary>A step of the cloud copy of one save ended, for the outcome lines: the save, and what it did.</summary>
    public readonly struct CloudCopyEnd
    {
        public CloudCopyEnd(SaveFile file, CloudCopyOutcome outcome)
        {
            File = file;
            Outcome = outcome;
        }

        /// <summary>The save whose copy it is.</summary>
        public SaveFile File { get; }

        /// <summary>What the save did with its copy, or why the copy of the save stopped.</summary>
        public CloudCopyOutcome Outcome { get; }
    }

    /// <summary>
    /// The cloud copy of the signed-in player's saves that keep one,
    /// such as the settings, the match history and the achievement counters:
    /// a second copy in an online service (<see cref="ICloudSaves"/>), besides the player's XBOX saves.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The flow.</b> The game reads and writes only the player's saves.
    /// Once in each sign-in, when the main menu has opened for the player (<see cref="Begin"/>) and
    /// the player is signed in to the online service, the copy reads the cloud copy of each save,
    /// one at a time, and gives it to the save (<see cref="ICloudCopiedSave.TakeCloudCopy"/>).
    /// The save takes it in by its own rules, through its own write, and says what the copy should hold now.
    /// From then on, each write of the save that works sends the new content to the copy.
    /// </para>
    /// <para>
    /// <b>The rules of each save.</b> MonoGame NetRumble lets the copy of the settings win at the sign-in.
    /// NetRumble for Unity keeps the XBOX saves, which roam by themselves, as the first source: the settings take
    /// the copy only when the player has no settings of their own on the device, the match history adds the matches
    /// of the copy that it lacks, and the achievement counters merge as in MonoGame, so no counter goes down.
    /// So no change of the player is lost, also one that did not reach the online service before the end of a session.
    /// </para>
    /// <para>
    /// <b>One request at a time.</b> The copy waits for the answer of each request before it makes the next.
    /// It never starts a sign-in to the online service: a copy is not a choice of the player,
    /// so it waits while the player has none. A read that fails stops the copy of that save for the sign-in, so a later
    /// write never replaces a copy that the game could not see. A write that fails is dropped: the next write of the
    /// save sends its content again. A write that the save makes before its copy has been read waits for that read.
    /// </para>
    /// <para>
    /// <b>The player.</b> The copy follows one player at a time:
    /// the player of the last <see cref="Begin"/>, while that player stays signed in.
    /// When the player signs out or changes, the copy drops what waits, and an answer that comes later is dropped.
    /// </para>
    /// <para>
    /// <see cref="CopyEnded"/> gives each step for the outcome lines:
    /// the save and what it did, never a payload. Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    public sealed class CloudSaveSync : IDisposable
    {
        private readonly ICloudSaves _cloud;
        private readonly IOnlineSignIn _onlineSignIn;
        private readonly Func<PlatformUser?> _signedInPlayer;
        private readonly SaveCopy[] _copies;
        private PlatformUser? _player;

        // The one request that waits for its answer, the copy that it belongs to, and the payload of a write.
        private RequestId _request;
        private SaveCopy? _requestCopy;
        private byte[]? _sent;
        private bool _disposed;

        /// <param name="cloud">The cloud copy of the saves.</param>
        /// <param name="onlineSignIn">The player's sign-in to the online service, which each request needs.</param>
        /// <param name="signedInPlayer">Gives the signed-in player of the game,
        /// or null, so the copy ends when that player signs out or changes.</param>
        /// <param name="saves">The saves that keep a cloud copy, each with a file of its own.</param>
        public CloudSaveSync(
            ICloudSaves cloud,
            IOnlineSignIn onlineSignIn,
            Func<PlatformUser?> signedInPlayer,
            IReadOnlyList<ICloudCopiedSave> saves)
        {
            _cloud = cloud ?? throw new ArgumentNullException(nameof(cloud));
            _onlineSignIn = onlineSignIn ?? throw new ArgumentNullException(nameof(onlineSignIn));
            _signedInPlayer = signedInPlayer ?? throw new ArgumentNullException(nameof(signedInPlayer));
            _ = saves ?? throw new ArgumentNullException(nameof(saves));
            _copies = new SaveCopy[saves.Count];

            for (var index = 0; index < saves.Count; index++)
            {
                var copy = new SaveCopy(
                    this,
                    saves[index] ?? throw new ArgumentException("Each save must be given.", nameof(saves)));
                _copies[index] = copy;
                copy.Save.Written += copy.OnWritten;
            }

            _cloud.Completed += OnCompleted;
        }

        /// <summary>
        /// A step of the copy of one save ended: the save, and what it did.
        /// Only the start-up listens, for its outcome line.
        /// </summary>
        public event Action<CloudCopyEnd>? CopyEnded;

        /// <summary>
        /// The main menu has opened for <paramref name="player"/>, so the player's saves have loaded:
        /// the copy of this sign-in starts. A call for the player that the copy follows
        /// already does nothing, so the copy reads each save once in each sign-in.
        /// </summary>
        public void Begin(PlatformUser player)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (_disposed || ReferenceEquals(player, _player))
            {
                return;
            }

            Follow(player);
        }

        /// <summary>
        /// Ends the copy of a player who signed out or changed, and starts the next request while the
        /// player is signed in to the online service. Call it once a frame, after the sign-in services.
        /// </summary>
        public void Update()
        {
            if (_disposed)
            {
                return;
            }

            if (_player is { } followed && !ReferenceEquals(_signedInPlayer(), followed))
            {
                Follow(null);
            }

            if (_player is not { } player || !_request.IsNone || _onlineSignIn.State != OnlineSignInState.SignedIn)
            {
                return;
            }

            StartNext(player);
        }

        /// <summary>
        /// The end of the game: the copy stops following the saves and the service.
        /// A request that runs goes on, and its answer is dropped.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _cloud.Completed -= OnCompleted;

            foreach (var copy in _copies)
            {
                copy.Save.Written -= copy.OnWritten;
            }

            Follow(null);
        }

        // Starts the copy of a player, or ends the copy when the player is null.
        // The answer of a request of the earlier player is dropped.
        private void Follow(PlatformUser? player)
        {
            _player = player;
            _request = RequestId.None;
            _requestCopy = null;
            _sent = null;

            foreach (var copy in _copies)
            {
                copy.Reset();
            }
        }

        // The reads of the copies come first, each once its save is ready; then the writes of the contents that wait.
        private void StartNext(PlatformUser player)
        {
            foreach (var copy in _copies)
            {
                if (copy.State == CopyState.NotRead && copy.Save.IsReadyFor(player))
                {
                    Send(copy, _cloud.Read(copy.Save.File), null);
                    return;
                }
            }

            foreach (var copy in _copies)
            {
                if (copy.State == CopyState.Read && copy.TakeWaiting() is { } payload)
                {
                    Send(copy, _cloud.Write(copy.Save.File, payload), payload);
                    return;
                }
            }
        }

        private void Send(SaveCopy copy, RequestId request, byte[]? sent)
        {
            _request = request;
            _requestCopy = copy;
            _sent = sent;
        }

        private void OnCompleted(RequestId request, CloudSaveResult result)
        {
            if (request.IsNone || request != _request || _requestCopy is not { } copy || _player is not { } player)
            {
                return;
            }

            var sent = _sent;
            _request = RequestId.None;
            _requestCopy = null;
            _sent = null;

            if (sent is null)
            {
                TakeRead(copy, player, result);
            }
            else
            {
                copy.EndWrite(result.Succeeded ? sent : null);
            }
        }

        // The save takes the copy in, by its own rules, and says what the copy should hold now.
        private void TakeRead(SaveCopy copy, PlatformUser player, CloudSaveResult result)
        {
            if (!result.Succeeded)
            {
                copy.Stop();
                CopyEnded?.Invoke(new CloudCopyEnd(copy.Save.File, CloudCopyOutcome.NotRead));
                return;
            }

            var cloudPayload = result.Payload.ToArray();
            var answer = copy.Save.TakeCloudCopy(player, cloudPayload, _cloud.MaxPayloadBytes);

            switch (answer.Outcome)
            {
                case CloudCopyOutcome.NotReady:
                    // The saves let go of the player, as at a suspend, before the answer came.
                    // The copy is read again once they are ready.
                    break;

                case CloudCopyOutcome.ReadFailed:
                case CloudCopyOutcome.WriteFailed:
                    copy.Stop();
                    break;

                default:
                    copy.Read(cloudPayload, answer.Upload.Span);
                    break;
            }

            CopyEnded?.Invoke(new CloudCopyEnd(copy.Save.File, answer.Outcome));
        }

        // A write of a save worked: the copy gets its new content,
        // unless the copy of the save has stopped in this sign-in.
        private void TakeWrite(SaveCopy copy, PlatformUser player, ReadOnlyMemory<byte> payload)
        {
            if (_disposed || !ReferenceEquals(player, _player) || copy.State == CopyState.Stopped)
            {
                return;
            }

            copy.Wait(copy.Save.CloudCopyOf(payload.Span, _cloud.MaxPayloadBytes));
        }

        private enum CopyState : byte
        {
            // The copy of the save has not been read in this sign-in.
            NotRead,

            // The save has taken the copy in, so its writes go to the copy.
            Read,

            // The read of the copy, or the save's own read or write, failed:
            // nothing of the save goes to the copy in this sign-in.
            Stopped,
        }

        // The copy of one save in the sign-in that the copy follows.
        private sealed class SaveCopy
        {
            private readonly CloudSaveSync _owner;

            // What the copy holds, as far as this sign-in knows:
            // from its read, or from the last write that worked. Null when unknown.
            private byte[]? _inCloud;

            // The newest content that the copy should hold and that no request has sent yet.
            private byte[]? _waiting;

            public SaveCopy(CloudSaveSync owner, ICloudCopiedSave save)
            {
                _owner = owner;
                Save = save;
            }

            public ICloudCopiedSave Save { get; }

            public CopyState State { get; private set; }

            public void OnWritten(PlatformUser player, ReadOnlyMemory<byte> payload)
                => _owner.TakeWrite(this, player, payload);

            public void Reset()
            {
                State = CopyState.NotRead;
                _inCloud = null;
                _waiting = null;
            }

            public void Stop()
            {
                State = CopyState.Stopped;
                _waiting = null;
            }

            // The save has taken the copy in: the copy holds the payload that
            // the read found, and the save's upload waits, when it has one.
            public void Read(byte[] cloudPayload, ReadOnlySpan<byte> upload)
            {
                State = CopyState.Read;
                _inCloud = cloudPayload.Length > 0 ? cloudPayload : null;

                if (!upload.IsEmpty)
                {
                    _waiting = upload.ToArray();
                }
            }

            // Content for the copy: it replaces content that waits, because only the newest content counts.
            public void Wait(byte[] content)
            {
                if (content.Length > 0)
                {
                    _waiting = content;
                }
            }

            // The content that waits, or null when none waits or the copy holds it already.
            public byte[]? TakeWaiting()
            {
                var content = _waiting;
                _waiting = null;
                return content is null || (_inCloud is { } held && content.AsSpan().SequenceEqual(held))
                    ? null
                    : content;
            }

            // A write ended: the copy holds what it sent, or, after a failure, something unknown.
            public void EndWrite(byte[]? held) => _inCloud = held;
        }
    }
}

// The game's adapter of gamer pictures, through Unity's GDK package: the player's own from XUser, others from profiles.
// Ported from MonoGame NetRumble GamerPictureCache.cs and GameCoreSocialService.cs.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Social;
using UnityEngine.Networking;
#if MICROSOFT_GDK_SUPPORT
using Gdk = global::Unity.XGamingRuntime;
#endif

namespace NetRumble.Adapters.Xbox
{
    /// <summary>Whose gamer picture a read gave: the signed-in player's own, or another player's.</summary>
    public enum GamerPictureSource
    {
        /// <summary>
        /// The signed-in player's own picture, which the platform gives (<c>XUserGetGamerPictureAsync</c>).
        /// </summary>
        Own,

        /// <summary>
        /// Another player's picture, which the game downloads from the picture address of the player's profile.
        /// </summary>
        Other,
    }

    /// <summary>Why a read that ended without a call's failure gave no picture.</summary>
    public enum GamerPictureProblem
    {
        /// <summary>No such problem.</summary>
        None,

        /// <summary>The player's profile gave no picture address that the game downloads: none, or not HTTPS.</summary>
        NoAddress,

        /// <summary>The answer was not a supported image.</summary>
        NotPicture,

        /// <summary>The answer was larger than the game keeps for a picture.</summary>
        TooLarge,
    }

    /// <summary>
    /// The end of one read of a gamer picture, for the start-up's outcome line.
    /// It holds no Xbox ID, no picture and no address.
    /// </summary>
    public readonly struct GamerPictureEnd
    {
        internal GamerPictureEnd(
            GamerPictureSource source,
            PlatformResult result,
            int code,
            int httpStatus,
            GamerPictureProblem problem,
            TimeSpan duration,
            GamerPictureAnswerKind answerKind,
            int answerBytes)
        {
            Source = source;
            Result = result;
            Code = code;
            HttpStatus = httpStatus;
            Problem = problem;
            Duration = duration;
            AnswerKind = answerKind;
            AnswerBytes = answerBytes;
        }

        /// <summary>Whose picture the read gave.</summary>
        public GamerPictureSource Source { get; }

        /// <summary>Ok when the read kept a picture; otherwise the status of the read that gave none.</summary>
        public PlatformResult Result { get; }

        /// <summary>The HRESULT of the GDK call of the signed-in player's own picture, or 0.</summary>
        public int Code { get; }

        /// <summary>The HTTP status of a download that the server refused, or 0.</summary>
        public int HttpStatus { get; }

        /// <summary>
        /// Why a read with no failed call gave no picture, or <see cref="GamerPictureProblem.None"/>.
        /// </summary>
        public GamerPictureProblem Problem { get; }

        /// <summary>The time from the start of the read to its end.</summary>
        public TimeSpan Duration { get; }

        public GamerPictureAnswerKind AnswerKind { get; }

        public int AnswerBytes { get; }
    }

    public enum GamerPictureAnswerKind
    {
        None,
        Empty,
        Png,
        Jpeg,
        Gif,
        Webp,
        Bmp,
        Gzip,
        Markup,
        Json,
        Text,
        Other,
    }

    /// <summary>
    /// The end of one read of picture addresses from the profiles of XBOX services,
    /// for the start-up's outcome line. It holds counts and the code only.
    /// </summary>
    public readonly struct GamerPictureAddressesEnd
    {
        internal GamerPictureAddressesEnd(PlatformResult result, int code, int asked, int found, TimeSpan duration)
        {
            Result = result;
            Code = code;
            Asked = asked;
            Found = found;
            Duration = duration;
        }

        /// <summary>Ok when XBOX services answered the read; otherwise the status of the read.</summary>
        public PlatformResult Result { get; }

        /// <summary>The HRESULT of the read, or 0.</summary>
        public int Code { get; }

        /// <summary>The players whom the read asked for.</summary>
        public int Asked { get; }

        /// <summary>The players whose profile gave a picture address that the game downloads.</summary>
        public int Found { get; }

        /// <summary>The time from the start of the read to its answer.</summary>
        public TimeSpan Duration { get; }
    }

    /// <summary>
    /// NetRumble's adapter of the gamer pictures of players (<see cref="IPlayerPictures"/>),
    /// through Unity's GDK package: the signed-in player's own picture from the platform,
    /// and every other player's picture from the picture address of the player's XBOX profile.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The reads.</b> MonoGame NetRumble reads the game picture address of each profile and downloads it.
    /// This adapter does the same for every other player: one read of profiles (<c>XblProfileGetUserProfilesAsync</c>)
    /// for the players whose pictures wait, 30 players at most, as the friends' reads of the activity's adapter,
    /// and then a download of each address (<c>gameDisplayPictureResizeUri</c>) at 64 by 64 pixels in PNG,
    /// at most four at once. The signed-in player's own picture comes from the platform
    /// (<c>XUserGetGamerPictureAsync</c>, 64 by 64 pixels), with no address and no download.
    /// Only an HTTPS address is downloaded. Each picture read has the time limit that the start-up gives,
    /// MonoGame's 10 seconds; a read of profiles has none of its own, because XBOX services limit each read.
    /// </para>
    /// <para>
    /// <b>The pictures</b> stay in a bounded shelf (<see cref="GamerPictureShelf"/>) with MonoGame's lifetime:
    /// until the account changes, and a new read after 30 minutes when a row holds the player again.
    /// A read that gives no picture is an answer, so no row asks again before that time.
    /// A sign-out, another account, a sign-in again of the same account and a change of its privileges
    /// forget every picture, as MonoGame forgets them (XR-052), and the reads that run no longer count.
    /// </para>
    /// <para>
    /// <b>Privacy.</b> A picture, its address and an Xbox ID name a player: the adapter never writes them to a log,
    /// never sends a picture anywhere, and keeps pictures in memory only. A download sends no token.
    /// The ends that it raises (<see cref="ReadEnded"/>, <see cref="AddressesEnded"/>,
    /// <see cref="Forgot"/>) hold statuses, codes, kinds, counts and times only.
    /// </para>
    /// <para>
    /// <b>Records.</b> The host of the Gaming Runtime and <see cref="XboxServicesHost"/> each keep a record
    /// of a GDK call until its callback has run, so neither the runtime nor XBOX services stop under it.
    /// Every download is disposed when it ends, and at <see cref="Dispose"/>. Only a build with "Build for
    /// Microsoft GDK" on compiles the GDK calls; in every other build, and while the Gaming Runtime or the
    /// XBOX user is not there, the reads wait, and no picture comes. Use the adapter on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class XboxGamerPictures : IPlayerPictures, IDisposable
    {
        /// <summary>
        /// The most players whom the adapter keeps: eight times the eight places of the lobby's roster.
        /// </summary>
        internal const int Capacity = 64;

        /// <summary>
        /// The age of a kept answer after which a new hold reads the player again:
        /// MonoGame's lifetime of a picture address.
        /// </summary>
        internal static readonly TimeSpan RefreshAfter = TimeSpan.FromMinutes(30);

        // The most downloads at once.
        private const int MostDownloads = 4;

        // The largest answer that the adapter keeps as a picture: a 64-pixel picture has a few kilobytes.
        private const int MostPictureBytes = 256 * 1024;

        // The size and the format of a download, which the resizable address of a profile takes after its own query.
        private const string PictureQuery = "format=png&w=64&h=64";
        private const int Utf8BomLength = 3;

        private static readonly (
            string Signature,
            int Offset,
            string? SecondarySignature,
            int SecondaryOffset,
            GamerPictureAnswerKind Kind)[] AnswerSignatures =
        {
            ("\u0089PNG\r\n\u001a\n", 0, null, 0, GamerPictureAnswerKind.Png),
            ("\u00ff\u00d8\u00ff", 0, null, 0, GamerPictureAnswerKind.Jpeg),
            ("GIF87a", 0, null, 0, GamerPictureAnswerKind.Gif),
            ("GIF89a", 0, null, 0, GamerPictureAnswerKind.Gif),
            ("RIFF", 0, "WEBP", 8, GamerPictureAnswerKind.Webp),
            ("BM", 0, null, 0, GamerPictureAnswerKind.Bmp),
            ("\u001f\u008b", 0, null, 0, GamerPictureAnswerKind.Gzip),
        };

        private readonly GamingRuntimeHost _runtime;
        private readonly XboxServicesHost _services;
        private readonly XboxUsers _users;
        private readonly IMonotonicClock _clock;
        private readonly long _readLimit;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly GamerPictureShelf _shelf =
            new GamerPictureShelf(Capacity, (long)RefreshAfter.TotalMilliseconds);

        // The players of the next read of profiles. Reused.
        private readonly List<ulong> _asked = new List<ulong>();

        // The picture addresses that wait for their download, oldest first, and the downloads that run.
        private readonly Queue<(ulong XboxUserId, Uri Address)> _addresses =
            new Queue<(ulong XboxUserId, Uri Address)>();
        private readonly List<Download> _downloads = new List<Download>();
        private OwnRead? _ownRead;
        private AddressRead? _addressRead;
        private bool _disposed;

        /// <param name="runtime">The host of the Gaming Runtime,
        /// whose queue runs the callbacks of the GDK calls.</param>
        /// <param name="services">The game's XBOX services,
        /// which give the services context of the profile reads.</param>
        /// <param name="users">The XBOX user of the game:
        /// the signed-in player, whose handle reads the own picture.</param>
        /// <param name="clock">The clock of the time limits,
        /// of the lifetime of an answer and of the times of the outcome lines.</param>
        /// <param name="readLimit">The time limit of one picture read.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The time limit is not positive.</exception>
        public XboxGamerPictures(
            GamingRuntimeHost runtime,
            XboxServicesHost services,
            XboxUsers users,
            IMonotonicClock clock,
            TimeSpan readLimit)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            _services = services ?? throw new ArgumentNullException(nameof(services));
            _users = users ?? throw new ArgumentNullException(nameof(users));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));

            if (readLimit <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(readLimit),
                    readLimit,
                    "A picture read needs a time limit.");
            }

            _readLimit = (long)readLimit.TotalMilliseconds;
        }

        /// <summary>
        /// A picture read ended: with a picture, or with none and why. Raised from <see cref="Update"/>.
        /// </summary>
        public event Action<GamerPictureEnd>? ReadEnded;

        /// <summary>
        /// A read of picture addresses from the profiles of XBOX services ended. Raised from <see cref="Update"/>.
        /// </summary>
        public event Action<GamerPictureAddressesEnd>? AddressesEnded;

        /// <summary>
        /// A change of the account forgot this many kept pictures. Raised only when the adapter kept one.
        /// </summary>
        public event Action<int>? Forgot;

        /// <inheritdoc />
        public int Version
        {
            get
            {
                _thread.Verify();
                return _shelf.Version;
            }
        }

        /// <inheritdoc />
        public void Hold(string xboxUserId)
        {
            _thread.Verify();
            var player = XboxUserIdText.Parse(xboxUserId, nameof(xboxUserId));

            if (!_disposed)
            {
                _shelf.Hold(player, _clock.NowMilliseconds);
            }
        }

        /// <inheritdoc />
        public void Release(string xboxUserId)
        {
            _thread.Verify();
            var player = XboxUserIdText.Parse(xboxUserId, nameof(xboxUserId));

            if (!_disposed)
            {
                _shelf.Release(player, _clock.NowMilliseconds);
            }
        }

        /// <inheritdoc />
        public bool TryGetPicture(string xboxUserId, out PlayerPicture picture)
        {
            _thread.Verify();
            return _shelf.TryGetPicture(XboxUserIdText.Parse(xboxUserId, nameof(xboxUserId)), out picture);
        }

        /// <summary>
        /// The signed-in player changed: a sign-in, a sign-out or another account. Every picture goes,
        /// because the reads used the services context and the privacy of the earlier player.
        /// </summary>
        public void PlayerChanged(PlatformUser? player) => ForgetAccount();

        /// <summary>
        /// The system changed the signed-in player's account. A sign-out, a sign-in again
        /// and a change of the privileges forget every picture, as MonoGame forgets them,
        /// because the answers came with credentials or permissions that changed. A new gamertag keeps them.
        /// </summary>
        public void AccountChanged(AccountChange change)
        {
            switch (change)
            {
                case AccountChange.SigningOut:
                case AccountChange.SignedOut:
                case AccountChange.SignedInAgain:
                case AccountChange.PrivilegesChanged:
                    ForgetAccount();
                    break;
            }
        }

        /// <summary>
        /// Ends the reads whose answer came or whose time ran out, and starts the reads that wait.
        /// Call it once a frame, after the dispatch of the host of the Gaming Runtime.
        /// Raises <see cref="ReadEnded"/> and <see cref="AddressesEnded"/>.
        /// </summary>
        public void Update()
        {
            _thread.Verify();

            if (_disposed)
            {
                return;
            }

            var now = _clock.NowMilliseconds;
            EndOwnRead(now);
            EndAddressRead(now);
            EndDownloads(now);
            StartOwnRead(now);
            StartAddressRead(now);
            StartDownloads(now);
        }

        /// <summary>
        /// The end of the game: the downloads stop and go, and the answers of
        /// the GDK calls that still run are dropped. A second call does nothing.
        /// </summary>
        public void Dispose()
        {
            _thread.Verify();

            if (_disposed)
            {
                return;
            }

            _disposed = true;
            DropReads();
        }

        // A sign-out or another account: the reads that run no longer count, and every picture goes.
        private void ForgetAccount()
        {
            _thread.Verify();

            if (_disposed)
            {
                return;
            }

            DropReads();
            var forgotten = _shelf.PictureCount;
            _shelf.ForgetAll();

            if (forgotten > 0)
            {
                Forgot?.Invoke(forgotten);
            }
        }

        private void DropReads()
        {
            _ownRead?.Drop();
            _ownRead = null;
            _addressRead?.Drop();
            _addressRead = null;
            _addresses.Clear();

            foreach (var download in _downloads)
            {
                download.Dispose();
            }

            _downloads.Clear();
        }

        private void EndOwnRead(long now)
        {
            if (_ownRead is not { } read)
            {
                return;
            }

            if (read.HasAnswer)
            {
                _ownRead = null;

                if (read.Image is null)
                {
                    EndWithoutPicture(
                        read.XboxUserId,
                        GamerPictureSource.Own,
                        PlatformResult.Fail(
                            PlatformStatus.Failed,
                            "The platform gave no picture of the signed-in player."),
                        read.Code,
                        0,
                        GamerPictureProblem.None,
                        now - read.StartedAt,
                        now);
                }
                else
                {
                    EndWithAnswer(read.XboxUserId, GamerPictureSource.Own, read.Image, now - read.StartedAt, now);
                }

                return;
            }

            if (now - read.StartedAt >= _readLimit)
            {
                // The GDK call goes on until its callback, which only ends its record.
                read.Drop();
                _ownRead = null;
                EndWithoutPicture(
                    read.XboxUserId,
                    GamerPictureSource.Own,
                    PlatformResult.Fail(PlatformStatus.TimedOut, "The platform gave no picture in time."),
                    0,
                    0,
                    GamerPictureProblem.None,
                    now - read.StartedAt,
                    now);
            }
        }

        private void EndAddressRead(long now)
        {
            if (_addressRead is not { } read || !read.HasAnswer)
            {
                return;
            }

            _addressRead = null;
            var found = 0;

            foreach (var xboxUserId in read.Asked)
            {
                if (read.TryGetAddress(xboxUserId, out var address))
                {
                    found++;
                    _addresses.Enqueue((xboxUserId, address));
                }
                else if (read.Succeeded)
                {
                    EndWithoutPicture(
                        xboxUserId,
                        GamerPictureSource.Other,
                        PlatformResult.Fail(PlatformStatus.Failed, "The profile gave no picture address."),
                        0,
                        0,
                        GamerPictureProblem.NoAddress,
                        now - read.StartedAt,
                        now);
                }
                else
                {
                    // The line of the read says why, once for all its players.
                    _shelf.KeepNone(xboxUserId, now);
                }
            }

            var result = read.Succeeded
                ? PlatformResult.Ok()
                : PlatformResult.Fail(
                    PlatformStatus.Failed,
                    GdkCallText.Describe("XblProfileGetUserProfilesAsync", read.Code));
            AddressesEnded?.Invoke(
                new GamerPictureAddressesEnd(
                    result,
                    read.Code,
                    read.Asked.Length,
                    found,
                    TimeSpan.FromMilliseconds(now - read.StartedAt)));
        }

        private void EndDownloads(long now)
        {
            var index = 0;

            while (index < _downloads.Count)
            {
                var download = _downloads[index];

                if (!TryEnd(download, now))
                {
                    index++;
                    continue;
                }

                _downloads.RemoveAt(index);
                download.Dispose();
            }
        }

        // Ends a download that has its answer, that grew too large or whose time ran out. False while it runs.
        private bool TryEnd(Download download, long now)
        {
            var player = download.XboxUserId;
            var duration = now - download.StartedAt;

            if (download.ReceivedBytes > MostPictureBytes)
            {
                EndWithoutPicture(
                    player,
                    GamerPictureSource.Other,
                    PlatformResult.Fail(PlatformStatus.Failed, "The picture was too large."),
                    0,
                    0,
                    GamerPictureProblem.TooLarge,
                    duration,
                    now);
                return true;
            }

            if (!download.IsDone)
            {
                if (duration < _readLimit)
                {
                    return false;
                }

                EndWithoutPicture(
                    player,
                    GamerPictureSource.Other,
                    PlatformResult.Fail(PlatformStatus.TimedOut, "The picture did not come in time."),
                    0,
                    0,
                    GamerPictureProblem.None,
                    duration,
                    now);
                return true;
            }

            switch (download.Result)
            {
                case UnityWebRequest.Result.Success:
                    EndWithAnswer(player, GamerPictureSource.Other, download.TakeBytes(), duration, now);
                    break;

                case UnityWebRequest.Result.ConnectionError:
                    EndWithoutPicture(
                        player,
                        GamerPictureSource.Other,
                        PlatformResult.Fail(PlatformStatus.NetworkFailure, "The picture could not be downloaded."),
                        0,
                        0,
                        GamerPictureProblem.None,
                        duration,
                        now);
                    break;

                default:
                    EndWithoutPicture(
                        player,
                        GamerPictureSource.Other,
                        PlatformResult.Fail(PlatformStatus.Failed, "The server refused the picture."),
                        0,
                        download.HttpStatus,
                        GamerPictureProblem.None,
                        duration,
                        now);
                    break;
            }

            return true;
        }

        // Keeps an answer in a format that the view decodes, when it has an allowed size.
        private void EndWithAnswer(ulong xboxUserId, GamerPictureSource source, byte[]? image, long duration, long now)
        {
            var answerKind = ClassifyAnswer(image);

            if (image is null || !IsSupportedImageFormat(answerKind))
            {
                EndWithoutPicture(
                    xboxUserId,
                    source,
                    PlatformResult.Fail(PlatformStatus.Failed, "The answer was not a supported image."),
                    0,
                    0,
                    GamerPictureProblem.NotPicture,
                    duration,
                    now,
                    answerKind,
                    image?.Length ?? 0);
                return;
            }

            if (image.Length > MostPictureBytes)
            {
                EndWithoutPicture(
                    xboxUserId,
                    source,
                    PlatformResult.Fail(PlatformStatus.Failed, "The picture was too large."),
                    0,
                    0,
                    GamerPictureProblem.TooLarge,
                    duration,
                    now);
                return;
            }

            _shelf.Keep(xboxUserId, image, now);
            ReadEnded?.Invoke(
                new GamerPictureEnd(
                    source,
                    PlatformResult.Ok(),
                    0,
                    0,
                    GamerPictureProblem.None,
                    TimeSpan.FromMilliseconds(duration),
                    GamerPictureAnswerKind.None,
                    0));
        }

        private void EndWithoutPicture(
            ulong xboxUserId,
            GamerPictureSource source,
            PlatformResult result,
            int code,
            int httpStatus,
            GamerPictureProblem problem,
            long duration,
            long now,
            GamerPictureAnswerKind answerKind = GamerPictureAnswerKind.None,
            int answerBytes = 0)
        {
            _shelf.KeepNone(xboxUserId, now);
            ReadEnded?.Invoke(
                new GamerPictureEnd(
                    source,
                    result,
                    code,
                    httpStatus,
                    problem,
                    TimeSpan.FromMilliseconds(duration),
                    answerKind,
                    answerBytes));
        }

        private void StartOwnRead(long now)
        {
#if MICROSOFT_GDK_SUPPORT
            // Without the runtime or the user, the read waits.
            if (_ownRead is not null
                || !_runtime.IsRunning
                || _users.UserHandle is not { } user
                || !TryGetOwnId(out var own)
                || !_shelf.TryTake(own))
            {
                return;
            }

            var read = new OwnRead(own, now, _runtime.BeginCall());
            _ownRead = read;

            // When the read cannot start, Unity's GDK package calls back at once with the failure.
            _ = Gdk.SDK.XUserGetGamerPictureAsync(user, Gdk.XUserGamerPictureSize.Small, read.Receive);
#endif
        }

        private void StartAddressRead(long now)
        {
#if MICROSOFT_GDK_SUPPORT
            // The signed-in player's own picture comes from the platform, not from a profile.
            // Without the runtime or a services context, no read starts: the players wait.
            _ = TryGetOwnId(out var own);

            if (_addressRead is not null
                || !_runtime.IsRunning
                || !_shelf.HasWaitingOtherThan(own)
                || _services.TryGetContext(out var context).Failed
                || context is null)
            {
                return;
            }

            _asked.Clear();
            _shelf.TakeWaiting(_asked, XboxActivity.PlayersPerCall, own);
            var read = new AddressRead(_asked.ToArray(), now, _runtime.BeginCall(), _services);
            _addressRead = read;
            _services.BeginCall();

            // When the read cannot start, Unity's GDK package calls back at once with the failure.
            Gdk.SDK.XBL.XblProfileGetUserProfilesAsync(context, read.Asked, read.Receive);
#endif
        }

        private void StartDownloads(long now)
        {
            while (_downloads.Count < MostDownloads && _addresses.Count > 0)
            {
                var (xboxUserId, address) = _addresses.Dequeue();
                _downloads.Add(new Download(xboxUserId, address, now));
            }
        }

        // The Xbox ID of the signed-in player, or 0 when nobody is signed in.
        private bool TryGetOwnId(out ulong xboxUserId)
            => ulong.TryParse(
                _users.CurrentUser?.XboxUserId,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out xboxUserId)
                && xboxUserId != 0;

        private static bool IsSupportedImageFormat(GamerPictureAnswerKind answerKind)
            => answerKind == GamerPictureAnswerKind.Png || answerKind == GamerPictureAnswerKind.Jpeg;

        private static GamerPictureAnswerKind ClassifyAnswer(byte[]? image)
        {
            if (image is null || image.Length == 0)
            {
                return GamerPictureAnswerKind.Empty;
            }

            foreach (var signature in AnswerSignatures)
            {
                if (StartsWithSignature(image, signature.Signature, signature.Offset)
                    && (signature.SecondarySignature is null
                        || StartsWithSignature(image, signature.SecondarySignature, signature.SecondaryOffset)))
                {
                    return signature.Kind;
                }
            }

            var index = image.Length >= Utf8BomLength && image[0] == 0xEF && image[1] == 0xBB && image[2] == 0xBF
                ? Utf8BomLength
                : 0;
            var hadWhitespace = false;

            while (index < image.Length && IsAsciiWhitespace(image[index]))
            {
                hadWhitespace = true;
                index++;
            }

            if (index == image.Length)
            {
                return hadWhitespace ? GamerPictureAnswerKind.Text : GamerPictureAnswerKind.Other;
            }

            if (image[index] == (byte)'<')
            {
                return GamerPictureAnswerKind.Markup;
            }

            if (image[index] == (byte)'{' || image[index] == (byte)'[')
            {
                return GamerPictureAnswerKind.Json;
            }

            var prefixLength = Math.Min(image.Length - index, 32);

            for (var prefixIndex = 0; prefixIndex < prefixLength; prefixIndex++)
            {
                if (!IsAsciiTextByte(image[index + prefixIndex]))
                {
                    return GamerPictureAnswerKind.Other;
                }
            }

            return GamerPictureAnswerKind.Text;
        }

        private static bool StartsWithSignature(byte[] image, string signature, int offset)
        {
            if (image.Length - offset < signature.Length)
            {
                return false;
            }

            for (var index = 0; index < signature.Length; index++)
            {
                if (image[offset + index] != signature[index])
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsAsciiWhitespace(byte value)
            => value == 0x09 || value == 0x0A || value == 0x0B || value == 0x0C || value == 0x0D || value == 0x20;

        private static bool IsAsciiTextByte(byte value)
            => value >= 0x20 && value <= 0x7E || value >= 0x09 && value <= 0x0D;

        // The download of a picture address: an absolute HTTPS address,
        // with the size and the format of a picture after its query.
        private static bool TryMakeDownloadAddress(string? address, [NotNullWhen(true)] out Uri? download)
        {
            download = null;
            var text = address?.Trim();

            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            var sized = text + (text!.IndexOf('?') >= 0 ? "&" : "?") + PictureQuery;
            return Uri.TryCreate(sized, UriKind.Absolute, out download) && download.Scheme == Uri.UriSchemeHttps;
        }

        /// <summary>
        /// The read of the signed-in player's own picture, and the record that it keeps until its callback has run.
        /// The GDK calls <see cref="Receive"/> on the main thread, in the host's dispatch,
        /// or inside the call when the read cannot start. The call returns into native code, so it must not throw.
        /// </summary>
        private sealed class OwnRead
        {
            private readonly GdkCall _record;
#if MICROSOFT_GDK_SUPPORT
            private bool _dropped;
#endif

            public OwnRead(ulong xboxUserId, long startedAt, GdkCall record)
            {
                XboxUserId = xboxUserId;
                StartedAt = startedAt;
                _record = record;
            }

            public ulong XboxUserId { get; }

            /// <summary>The reading of the clock at the start.</summary>
            public long StartedAt { get; }

            public bool HasAnswer { get; private set; }

            /// <summary>The HRESULT of the read, once it has its answer.</summary>
            public int Code { get; private set; }

            /// <summary>The picture, or null when the read failed.</summary>
            public byte[]? Image { get; private set; }

            /// <summary>Nobody waits for the answer any more.</summary>
            public void Drop()
            {
#if MICROSOFT_GDK_SUPPORT
                _dropped = true;
#endif
            }

#if MICROSOFT_GDK_SUPPORT
            /// <summary>
            /// The callback of the read. It keeps the answer unless
            /// the adapter dropped the read, and ends the record last.
            /// </summary>
            public void Receive(int hresult, byte[]? buffer)
            {
                if (!_dropped)
                {
                    Code = hresult;
                    Image = Gdk.HR.SUCCEEDED(hresult) ? buffer : null;
                    HasAnswer = true;
                }

                _record.End();
            }
#endif
        }

        /// <summary>
        /// One read of picture addresses from the profiles of XBOX services: the players that it asked for,
        /// the addresses that came, and the two records that it keeps until its callback has run.
        /// The GDK calls <see cref="Receive"/> on the main thread, in the host's dispatch,
        /// or inside the call when the read cannot start. The call returns into native code, so it must not throw.
        /// </summary>
        private sealed class AddressRead
        {
            private readonly GdkCall _record;
            private readonly XboxServicesHost _services;
            private readonly Dictionary<ulong, Uri> _addresses = new Dictionary<ulong, Uri>();
#if MICROSOFT_GDK_SUPPORT
            private bool _dropped;
#endif

            public AddressRead(ulong[] asked, long startedAt, GdkCall record, XboxServicesHost services)
            {
                Asked = asked;
                StartedAt = startedAt;
                _record = record;
                _services = services;
            }

            public ulong[] Asked { get; }

            /// <summary>The reading of the clock at the start.</summary>
            public long StartedAt { get; }

            public bool HasAnswer { get; private set; }

            /// <summary>True when XBOX services answered the read with profiles.</summary>
            public bool Succeeded { get; private set; }

            /// <summary>The HRESULT of the read, once it has its answer.</summary>
            public int Code { get; private set; }

            /// <summary>Gets the download address of the picture of a player whom the read asked for.</summary>
            public bool TryGetAddress(ulong xboxUserId, [NotNullWhen(true)] out Uri? address)
                => _addresses.TryGetValue(xboxUserId, out address);

            /// <summary>Nobody waits for the answer any more.</summary>
            public void Drop()
            {
#if MICROSOFT_GDK_SUPPORT
                _dropped = true;
#endif
            }

#if MICROSOFT_GDK_SUPPORT
            /// <summary>
            /// The callback of the read. It keeps the addresses unless
            /// the adapter dropped the read, and ends the records last.
            /// </summary>
            public void Receive(int hresult, Gdk.XblUserProfile[]? profiles)
            {
                if (!_dropped)
                {
                    Keep(hresult, profiles);
                }

                _services.EndCall();
                _record.End();
            }

            private void Keep(int hresult, Gdk.XblUserProfile[]? profiles)
            {
                Code = hresult;
                HasAnswer = true;

                if (Gdk.HR.FAILED(hresult) || profiles is null)
                {
                    return;
                }

                Succeeded = true;

                foreach (var profile in profiles)
                {
                    // Only a player whom the read asked for gets an address. The game picture, as MonoGame reads it:
                    // the square picture that the shell shows beside a gamertag in a game.
                    if (profile is null
                        || Array.IndexOf(Asked, profile.XboxUserId) < 0
                        || !TryMakeDownloadAddress(profile.GameDisplayPictureResizeUri, out var address))
                    {
                        continue;
                    }

                    _addresses[profile.XboxUserId] = address;
                }
            }
#endif
        }

        /// <summary>
        /// The download of one picture: a GET of its HTTPS address, with no token, kept in memory only.
        /// </summary>
        private sealed class Download : IDisposable
        {
            private UnityWebRequest? _request;

            public Download(ulong xboxUserId, Uri address, long startedAt)
            {
                XboxUserId = xboxUserId;
                StartedAt = startedAt;
                _request = UnityWebRequest.Get(address);
                _request.SendWebRequest();
            }

            public ulong XboxUserId { get; }

            /// <summary>The reading of the clock at the start.</summary>
            public long StartedAt { get; }

            public bool IsDone => _request is null || _request.isDone;

            /// <summary>The bytes that came so far.</summary>
            public ulong ReceivedBytes => _request?.downloadedBytes ?? 0;

            public UnityWebRequest.Result Result => _request?.result ?? UnityWebRequest.Result.ConnectionError;

            /// <summary>The HTTP status of the answer, or 0.</summary>
            public int HttpStatus
                => _request is { } request && request.responseCode > 0 && request.responseCode <= int.MaxValue
                    ? (int)request.responseCode
                    : 0;

            /// <summary>The bytes of an answer that came whole: a new array, which nobody else holds.</summary>
            public byte[]? TakeBytes() => _request?.downloadHandler?.data;

            /// <summary>
            /// Stops a download that still runs, and lets its request go. A second call does nothing.
            /// </summary>
            public void Dispose()
            {
                var request = _request;
                _request = null;

                if (request is null)
                {
                    return;
                }

                if (!request.isDone)
                {
                    request.Abort();
                }

                request.Dispose();
            }
        }
    }
}

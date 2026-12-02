// The gamer pictures of the players: beside a name from XBOX, never beside a neutral label or with masked identities.
// Ported from MonoGame NetRumble GamerPictureCache.cs,
// FriendList.cs and ProfileList.cs.
#nullable enable

using System;
using System.Diagnostics.CodeAnalysis;
using NetRumble.Core;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Social;
using NetRumble.Screens.Focus;

namespace NetRumble.Screens
{
    public readonly struct ResultsPictureRowOutcome
    {
        public ResultsPictureRowOutcome(bool isLocalPlayer, bool requested, bool shown, bool masked, TimeSpan duration)
        {
            IsLocalPlayer = isLocalPlayer;
            Requested = requested;
            Shown = shown;
            Masked = masked;
            Duration = duration;
        }

        public bool IsLocalPlayer { get; }

        public bool Requested { get; }

        public bool Shown { get; }

        public bool Masked { get; }

        public TimeSpan Duration { get; }
    }

    /// <summary>
    /// The gamer pictures of the players as the screens show them, beside their names: the one way that a screen
    /// shows a player's picture, as <see cref="ScreenText"/> is the one way that it shows a player's name.
    /// </summary>
    /// <remarks>
    /// <para>
    /// MonoGame NetRumble shows a gamer picture beside each name of its list of friends to join and of its lists of
    /// players: the players of a match from its pause menu, the players of the results, and all friends (XR-046).
    /// Godot NetRumble shows none. NetRumble for Unity shows them where it shows those lists: the rows of the list
    /// of friends to join, the rows of the roster of the game menu, and the rows of the results of an online match.
    /// </para>
    /// <para>
    /// <b>The rules of the names hold for the pictures.</b> A picture shows who a player is as surely as a gamertag
    /// does, so a row shows one only where it shows the player's name from XBOX: the signed-in player's own
    /// picture beside the player's own name; another player's picture only while the gamertag that XBOX services
    /// confirmed shows, and never beside a neutral label such as "Player 2", so a picture never shows a player
    /// whom only a claim names; and a friend's picture beside the friend's name from the platform's friend list.
    /// A bot has none. A development run that masks identities (<see cref="IIdentityMask"/>) requests and
    /// decodes each eligible picture but shows a neutral tile where the picture would show. The decoded
    /// pixels never reach a Graphic, so a screenshot holds no picture identity. A release build has no mask.
    /// </para>
    /// <para>Call every member on the game's main thread.</para>
    /// </remarks>
    public sealed class PlayerPictures
    {
        private readonly IPlayerPictures _pictures;
        private readonly IOtherPlayerNames _otherPlayers;
        private readonly Func<PlatformUser?> _signedInPlayer;
        private readonly bool _masksIdentity;

        /// <param name="pictures">The gamer pictures of the platform.</param>
        /// <param name="otherPlayers">The names of the other players of an online session,
        /// with the confirmed Xbox ID behind each gamertag that shows.</param>
        /// <param name="signedInPlayer">The signed-in player,
        /// whose own picture shows beside the local player's name.</param>
        /// <param name="identityMask">The mask of a development run
        /// that hides identities, or null to show the pictures.</param>
        public PlayerPictures(
            IPlayerPictures pictures,
            IOtherPlayerNames otherPlayers,
            Func<PlatformUser?> signedInPlayer,
            IIdentityMask? identityMask)
        {
            _pictures = pictures ?? throw new ArgumentNullException(nameof(pictures));
            _otherPlayers = otherPlayers ?? throw new ArgumentNullException(nameof(otherPlayers));
            _signedInPlayer = signedInPlayer ?? throw new ArgumentNullException(nameof(signedInPlayer));
            _masksIdentity = identityMask is not null;
        }

        public event Action<ResultsPictureRowOutcome>? ResultsPictureRowEnded;

        internal void ReportResultsPictureRow(bool isLocalPlayer, bool requested, bool shown, TimeSpan duration)
            => ResultsPictureRowEnded?.Invoke(
                new ResultsPictureRowOutcome(isLocalPlayer, requested, shown, _masksIdentity, duration));

        /// <summary>
        /// Gives <paramref name="row"/>, whose words name <paramref name="player"/> through
        /// <see cref="ScreenText.PlayerName(PlayerState)"/>, the player's gamer picture,
        /// when the rules of the names let it show one, or a neutral tile in a masked development run.
        /// </summary>
        internal bool ShowOn(MenuRow row, PlayerState player)
        {
            if (row is null)
            {
                throw new ArgumentNullException(nameof(row));
            }

            if (!TryGetXboxUserId(player, out var xboxUserId))
            {
                row.ClearPicture();
                return false;
            }

            row.ShowPicture(_pictures, xboxUserId, _masksIdentity);
            return true;
        }

        /// <summary>
        /// Gives <paramref name="row"/>, whose words name <paramref name="friend"/>
        /// through <see cref="ScreenText.PlayerName(in FriendActivity)"/>,
        /// the friend's picture or a neutral tile in a masked development run.
        /// </summary>
        internal void ShowOn(MenuRow row, in FriendActivity friend)
        {
            if (row is null)
            {
                throw new ArgumentNullException(nameof(row));
            }

            if (friend.XboxUserId.Length == 0)
            {
                row.ClearPicture();
                return;
            }

            row.ShowPicture(_pictures, friend.XboxUserId, _masksIdentity);
        }

        private bool TryGetXboxUserId(PlayerState player, [MaybeNullWhen(false)] out string xboxUserId)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            xboxUserId = null;

            if (player.IsBot)
            {
                return false;
            }

            if (!player.IsLocalPlayer)
            {
                return _otherPlayers.TryGetXboxUserId(player, out xboxUserId);
            }

            if (_signedInPlayer()?.XboxUserId is not { Length: > 0 } own)
            {
                return false;
            }

            xboxUserId = own;
            return true;
        }
    }
}

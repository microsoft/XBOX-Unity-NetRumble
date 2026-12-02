// The words and the font of the screens: texts from the string table, the players' names, shown in TextMeshPro labels.
#nullable enable

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using NetRumble.Core;
using NetRumble.Core.Online;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Leaderboards;
using NetRumble.Platform.Social;
using NetRumble.Text;
using TMPro;
using UnityEngine;

namespace NetRumble.Screens
{
    /// <summary>
    /// Makes the words of the screens from the string table and the players' names, and the
    /// labels that show them in the game's font.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every screen gets its words and its labels from here, so one culture writes the numbers
    /// in every text, and one font draws every text.
    /// </para>
    /// <para>
    /// <see cref="PlayerName(PlatformUser)"/> is the one way that a screen shows a player's name, with
    /// <see cref="PlayerName(PlayerState)"/> for a player of a lobby or a match,
    /// <see cref="PlayerName(LeaderboardEntry)"/> for a player of the leaderboard,
    /// <see cref="PlayerName(in FriendActivity)"/> for a friend of the list of friends to join, and
    /// <see cref="PlayerName(in Friend)"/> for a friend of the friends' profiles. A development run can
    /// mask identities (<see cref="IIdentityMask"/>): it shows each name, and each other value that
    /// identifies an account, a device or a title (<see cref="IdentityValue"/>), in a masked form, so
    /// that a screenshot holds no identity. A release build has no mask.
    /// </para>
    /// </remarks>
    public sealed class ScreenText
    {
        private readonly TMP_FontAsset _font;
        private readonly PromptIcons _icons;
        private readonly CultureInfo _culture;
        private readonly IOtherPlayerNames _otherPlayers;
        private readonly IIdentityMask? _identityMask;

        /// <param name="font">The font asset of every label.</param>
        /// <param name="culture">The culture that writes the numbers in texts.</param>
        /// <param name="otherPlayers">The names of the other players of an online session.</param>
        /// <param name="identityMask">The mask of a development run
        /// that hides identities, or null to show them.</param>
        public ScreenText(
            TMP_FontAsset font,
            CultureInfo culture,
            IOtherPlayerNames otherPlayers,
            IIdentityMask? identityMask)
        {
            if (font == null)
            {
                throw new ArgumentNullException(nameof(font));
            }

            _font = font;
            _icons = PromptIcons.Create(font);
            _culture = culture ??  throw new ArgumentNullException(nameof(culture));
            _otherPlayers = otherPlayers ?? throw new ArgumentNullException(nameof(otherPlayers));
            _identityMask = identityMask;
        }

        private bool LabelsPlayers => _identityMask is { LabelsPlayers: true };

        public string NameForGlyphCheck(PlatformUser player)
        {
            if (LabelsPlayers) { return PlayerName(player); }
            return player.DisplayName;
        }

        internal string LobbyPlayerName(PlayerState player)
        {
            if (LabelsPlayers) { return PlayerName(player); }
            var name = PlayerName(player);
            return player.IsLocalPlayer ? Words(TextId.LobbyLocalPlayer, TextArgument.Text("player", name)) : name;
        }

        /// <summary>
        /// The number of characters that a person sees in <paramref name="text"/>: its text elements.
        /// </summary>
        public static int CharacterCount(string text)
            => new StringInfo(text ?? throw new ArgumentNullException(nameof(text))).LengthInTextElements;

        /// <summary>The name of <paramref name="player"/> as every screen shows it.</summary>
        public string PlayerName(PlatformUser player)
            => Shown((player ?? throw new ArgumentNullException(nameof(player))).DisplayName, player.XboxUserId);

        /// <summary>
        /// A value that identifies an account, a device or a title,
        /// such as the sandbox of a message, as a screen shows it.
        /// </summary>
        public string IdentityValue(string value) => Shown(value ?? throw new ArgumentNullException(nameof(value)));

        /// <summary>
        /// The name of <paramref name="player"/>, a player of a lobby or of a match,
        /// as every screen shows it: the name of the local player and of each bot;
        /// for another player of an online session, the gamertag that XBOX services confirmed,
        /// and a numbered label from the string table until it arrives; and no name for any other player.
        /// </summary>
        /// <remarks>
        /// Another player's name is only what that player's game claims until the XBOX services
        /// confirm the player, so a screen never shows the claim. The label, such as "Player 2",
        /// names the player's place in the session, so it is the same on each screen that shows the player.
        /// A name is not the game's text, so a label that shows one turns rich text off.
        /// </remarks>
        public string PlayerName(PlayerState player)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (player.IsLocalPlayer || player.IsBot)
            {
                if (_identityMask is not null && player.IsLocalPlayer) { return _identityMask.ShowLocal(
                    player.DisplayName); }
                return Shown(player.DisplayName);
            }

            if (_otherPlayers.TryGetGamertag(player, out var gamertag))
            {
                if (LabelsPlayers) { return Shown(
                    gamertag,
                    _otherPlayers.TryGetXboxUserId(player, out var id) ? id : string.Empty); }
                return Shown(gamertag);
            }

            if (LabelsPlayers) { return Shown(player.DisplayName); }
            return _otherPlayers.TryGetLabelNumber(player, out var number)
                ? Words(TextId.PlayerLabel, TextArgument.Number("number", number))
                : string.Empty;
        }

        /// <summary>
        /// The name of the player of an entry of the leaderboard,
        /// as every screen shows it: the name that the leaderboard gives the entry,
        /// or the word for an unknown player when the entry has no name, as Godot shows it.
        /// </summary>
        /// <remarks>A name is not the game's text, so a label or a row that shows one turns rich text off.</remarks>
        internal string PlayerName(LeaderboardEntry entry, string confirmedXboxUserId)
        {
            if (LabelsPlayers) { return Shown(
                entry.PlayerName.Length == 0 ? Words(TextId.LeaderboardUnknownPlayer) : entry.PlayerName,
                confirmedXboxUserId); }
            return PlayerName(entry);
        }

        public string PlayerName(LeaderboardEntry entry)
        {
            if (LabelsPlayers && entry.PlayerName.Length == 0) { return Shown(Words(TextId.LeaderboardUnknownPlayer)); }
            return entry.PlayerName.Length == 0 ? Words(TextId.LeaderboardUnknownPlayer) : Shown(entry.PlayerName);
        }

        /// <summary>
        /// The name of a friend of the list of friends to join, as every screen shows it: the name that the friend's
        /// activity gives, which is the gamertag, or the display name of a friend with no gamertag.
        /// </summary>
        /// <remarks>A name is not the game's text, so a label or a row that shows one turns rich text off.</remarks>
        public string PlayerName(in FriendActivity friend) => Shown(friend.Gamertag, friend.XboxUserId);

        /// <summary>
        /// The name of a friend of the player, as every screen shows it: the name that XBOX services
        /// give for the friend, which is the gamertag, or the display name of a friend with no gamertag.
        /// </summary>
        /// <remarks>A name is not the game's text, so a label or a row that shows one turns rich text off.</remarks>
        public string PlayerName(in Friend friend) => Shown(friend.Gamertag, friend.XboxUserId);

        /// <summary>The words of a text, with its placeholders filled.</summary>
        /// <param name="arguments">A value for each placeholder of the text.</param>
        public string Words(TextId id, params TextArgument[] arguments)
            => TextFormatter.Format(id, _culture, arguments);

        /// <summary>The words of a failure message, with its values filled.</summary>
        public string Words(FailureMessage message) => message.Format(_culture);

        /// <summary>The words of a send of typed text that did not go. False for an end that has no words.</summary>
        public bool TryWords(ChatSendEnd end, [NotNullWhen(true)] out string? words)
            => ChatTexts.TryFormat(end, _culture, out words);

        private string Shown(string value, string xboxUserId = "") => _identityMask?.Show(value, xboxUserId) ?? value;

        /// <summary>A new label that fills its parent: centred, in the game's font, and wrapped to its width.</summary>
        internal TextMeshProUGUI Label(RectTransform parent, string name, string words, TextStyle style)
        {
            var label = ScreenShapes.Area(parent, name).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = _font;
            label.spriteAsset = _icons.SpriteAsset;
            label.fontSize = style.Size;
            label.color = ScreenColours.Text;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.raycastTarget = false;
            label.text = words;
            return label;
        }

        /// <summary>
        /// The number of characters that <paramref name="label"/> draws. TextMeshPro lays the text out in the label's
        /// frame at once, and each character that it makes visible counts.
        /// </summary>
        /// <remarks>
        /// A space draws nothing, so it does not count. When the text does not fit, the label can cut it,
        /// and an ellipsis that TextMeshPro puts at the cut is not a character of the text,
        /// so it does not count either. TextMeshPro takes each code point as a character,
        /// where <see cref="CharacterCount"/> takes what a reader sees. A masked name has one X for each
        /// character that <see cref="CharacterCount"/> counts. Run-scoped labels and their local marker
        /// contain no spaces, so their visible-character count also equals their text-element count.
        /// </remarks>
        internal static int DrawnCharacters(TMP_Text label)
        {
            const char ellipsis = '\u2026';

            if (label == null)
            {
                throw new ArgumentNullException(nameof(label));
            }

            label.ForceMeshUpdate(ignoreActiveState: true);
            var info = label.textInfo;
            var drawn = 0;
            var lastDrawn = -1;

            for (var i = 0; i < info.characterCount; i++)
            {
                if (info.characterInfo[i].isVisible)
                {
                    drawn++;
                    lastDrawn = i;
                }
            }

            var endsWithAddedEllipsis =
                label.isTextTruncated && lastDrawn >= 0 && info.characterInfo[lastDrawn].character == ellipsis;
            return endsWithAddedEllipsis ? drawn - 1 : drawn;
        }
    }
}

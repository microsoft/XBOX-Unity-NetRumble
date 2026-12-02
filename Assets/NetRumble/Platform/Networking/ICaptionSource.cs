// NetRumble's seam for the captions of voice chat: the phrases of the other players that the chat service transcribed.
// Ported from MonoGame NetRumble PlayerProfile.cs and GameCorePartyService.cs.
#nullable enable

using System;

namespace NetRumble.Platform.Networking
{
    /// <summary>Whether the game asks the chat service for captions of the voices of the other players.</summary>
    /// <remarks>
    /// The values and their numbers are MonoGame NetRumble's, and the player's settings save the number. The default is
    /// <see cref="PlatformSetting"/>, as in MonoGame NetRumble. Godot NetRumble has no captions.
    /// </remarks>
    public enum CaptionMode : byte
    {
        /// <summary>
        /// Captions when the player's speech-to-text setting of the platform asks for them. The default.
        /// </summary>
        PlatformSetting = 0,

        /// <summary>Captions.</summary>
        On = 1,

        /// <summary>No captions.</summary>
        Off = 2,
    }

    /// <summary>A whole phrase of another player's voice, as the chat service transcribed it.</summary>
    public readonly struct CaptionLine
    {
        private readonly string? _text;

        /// <exception cref="ArgumentException">The speaker is <see cref="PlayerKey.None"/>.</exception>
        /// <exception cref="ArgumentNullException">The text is null.</exception>
        public CaptionLine(PlayerKey speaker, string text)
        {
            if (speaker.IsNone)
            {
                throw new ArgumentException("A caption has a speaker.", nameof(speaker));
            }

            Speaker = speaker;
            _text = text ?? throw new ArgumentNullException(nameof(text));
        }

        /// <summary>The player who spoke, from Party's authenticated chat control, never from the text.</summary>
        public PlayerKey Speaker { get; }

        /// <summary>
        /// The phrase. It comes from a player's voice, so show it as plain text,
        /// never as rich text, and never write it to a log.
        /// </summary>
        public string Text => _text ?? string.Empty;
    }

    /// <summary>NetRumble's seam for the captions of voice chat in an online session.</summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter implements it over the PlayFab adapter's captions of Party chat,
    /// and <see cref="NoCaptions"/> stands in when no chat service can transcribe voice.
    /// The chat service applies the XBOX rules: the adapter gives only phrases of players whom the
    /// local player may hear, each after the string verification of XBOX services accepted it,
    /// and the game rules check the first rule again for the players of the match.
    /// </para>
    /// <para>
    /// <b>The mode.</b> The game gives the player's setting with <see cref="SetMode"/>.
    /// The chat service decides what <see cref="CaptionMode.PlatformSetting"/> means: the PlayFab adapter cannot read
    /// the speech-to-text setting of the platform yet, so it turns captions on, as MonoGame NetRumble does.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. The adapter raises every event there, from its own
    /// update, and never while a call into the adapter runs.
    /// </para>
    /// </remarks>
    public interface ICaptionSource
    {
        /// <summary>
        /// True when the chat service can transcribe voice in this session. Otherwise no phrase ever comes.
        /// </summary>
        bool IsAvailable { get; }

        /// <summary>
        /// The mode that the game set last.
        /// It is <see cref="CaptionMode.Off"/> until the game gives the player's setting.
        /// </summary>
        CaptionMode Mode { get; }

        /// <summary>Asks the chat service for captions, or for none, as the player's setting says.</summary>
        void SetMode(CaptionMode mode);

        /// <summary>
        /// A whole phrase of another player's voice arrived, and the check of player text accepted it.
        /// </summary>
        event Action<CaptionLine>? LineReceived;

        /// <summary>The chat service could not transcribe a phrase of the player that the event names.</summary>
        event Action<PlayerKey>? LineFailed;
    }
}

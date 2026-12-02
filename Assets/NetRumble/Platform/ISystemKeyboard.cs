// NetRumble's seam for the system keyboard, where a player types a line of text, such as a join code or a chat message.
// Ported from Godot NetRumble nr_system_keyboard.gd, and from MonoGame
// NetRumble IPlatformUiService.cs.
#nullable enable

using System;

namespace NetRumble.Platform
{
    /// <summary>
    /// The kind of text that the system keyboard asks for, so the platform shows the keys that fit it.
    /// </summary>
    /// <remarks>Zero is not a kind, so an unset value never reads as one.</remarks>
    public enum TextEntryScope : byte
    {
        /// <summary>Letters and digits only, such as a join code.</summary>
        Alphanumeric = 1,

        /// <summary>A message for other players, with no emoji. The game checks it before it sends it.</summary>
        Chat = 2,
    }

    /// <summary>
    /// What the system keyboard asks the player for: the title of its window,
    /// the text that the window starts with, the most characters, and the kind of text.
    /// </summary>
    /// <remarks>
    /// The text that the window starts with is the player's own: never write it to a log.
    /// <see cref="ToString"/> shows only the kind of text and the most characters.
    /// </remarks>
    public readonly struct TextEntryRequest
    {
        /// <param name="title">The title of the window, from the string table.</param>
        /// <param name="text">The text that the window starts with: the text of the line, which can be empty.</param>
        /// <param name="maxLength">The most characters of the text. The platform takes it as a hint only.</param>
        /// <param name="scope">The kind of text.</param>
        /// <exception cref="ArgumentNullException"><paramref name="title"/>
        /// or <paramref name="text"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="maxLength"/> is not positive, or <paramref name="scope"/> is not a kind of text.
        /// </exception>
        public TextEntryRequest(string title, string text, int maxLength, TextEntryScope scope)
        {
            if (maxLength <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxLength),
                    maxLength,
                    "A line takes at least one character.");
            }

            if (scope != TextEntryScope.Alphanumeric && scope != TextEntryScope.Chat)
            {
                throw new ArgumentOutOfRangeException(nameof(scope), scope, "Not a kind of text.");
            }

            Title = title ?? throw new ArgumentNullException(nameof(title));
            Text = text ?? throw new ArgumentNullException(nameof(text));
            MaxLength = maxLength;
            Scope = scope;
        }

        /// <summary>The title of the window.</summary>
        public string Title { get; }

        /// <summary>The text that the window starts with. Never write it to a log.</summary>
        public string Text { get; }

        /// <summary>The most characters of the text, which the platform takes as a hint only.</summary>
        public int MaxLength { get; }

        /// <summary>The kind of text.</summary>
        public TextEntryScope Scope { get; }

        /// <summary>
        /// A text for a log line: the kind of text and the most characters, never the title or the text.
        /// </summary>
        public override string ToString() => Scope + " text of at most " + MaxLength + " characters";
    }

    /// <summary>
    /// The answer of the system keyboard: the text that the player confirmed, or why the window gave none.
    /// </summary>
    /// <remarks>
    /// The text is the player's own: never write it to a log.
    /// <see cref="ToString"/> shows only whether a text came, and the status.
    /// </remarks>
    public readonly struct TextEntryResult
    {
        private readonly string? _text;

        private TextEntryResult(PlatformResult outcome, string? text)
        {
            Outcome = outcome;
            _text = text;
        }

        /// <summary>
        /// How the window ended: Ok with the player's text, <see cref="PlatformStatus.Canceled"/> when the player
        /// closed the window with no text, which is not an error, or a failure when the window could not open.
        /// </summary>
        public PlatformResult Outcome { get; }

        /// <summary>
        /// The text that the player confirmed, exactly as the platform gave it, or empty. The platform takes the
        /// kind of text and the most characters only as a hint, so check it as typed text. Never write it to a log.
        /// </summary>
        public string Text => _text ?? string.Empty;

        /// <summary>True when the player confirmed a text, which can be empty.</summary>
        public bool HasText => Outcome.Succeeded;

        /// <summary>The player confirmed <paramref name="text"/> in the window.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
        public static TextEntryResult Typed(string text)
            => new TextEntryResult(PlatformResult.Ok(), text ?? throw new ArgumentNullException(nameof(text)));

        /// <summary>
        /// The window gave no text: <see cref="PlatformStatus.Canceled"/>, or a failure.
        /// An Ok outcome becomes Failed, because a window that gave no text did not work.
        /// </summary>
        public static TextEntryResult NoText(PlatformResult outcome)
            => new TextEntryResult(
                outcome.Succeeded ? PlatformResult.Fail(PlatformStatus.Failed, outcome.Diagnostics) : outcome,
                null);

        /// <summary>A text for a log line: whether a text came, and the status. Never the text.</summary>
        public override string ToString() => (HasText ? "a text, " : "no text, ") + Outcome.Status;
    }

    /// <summary>
    /// NetRumble's seam for the platform's system keyboard: the system's own window where a player
    /// who plays with a gamepad types a line of text, such as a join code or a chat message.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter implements it over the text entry of Unity's GDK package.
    /// The entries of a text open the window through it; the keyboard and the mouse type into the game's own line.
    /// </para>
    /// <para>
    /// <b>Requests.</b> <see cref="Show"/> returns a <see cref="RequestId"/> at once, and opens no window in the call:
    /// the window opens in the adapter's next update, one window at a time. The adapter answers each request exactly
    /// once with <see cref="Closed"/>, after the player closes the window, or when the window could not open,
    /// unless the caller gave the request back first. The player answers the window, so it has no deadline.
    /// </para>
    /// <para>
    /// <b>Abandon.</b> The game cannot close the window. A caller that stops waiting gives the
    /// request back with <see cref="Abandon"/>: the window stays open until the player closes it,
    /// and the adapter drops its answer, so a late text reaches nothing.
    /// </para>
    /// <para>
    /// <b>The text.</b> The platform takes the kind of text and the most characters only as a hint, so the game
    /// checks the text of the window as it checks typed text. The text is the player's own: never write it to a log.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. The adapter raises
    /// <see cref="Closed"/> there, from its own update, and never while a call into the adapter runs.
    /// </para>
    /// </remarks>
    public interface ISystemKeyboard
    {
        /// <summary>True while the platform can show its window now. An entry offers the window only then.</summary>
        bool IsAvailable { get; }

        /// <summary>
        /// Opens the platform's window for a line of text. The answer comes through <see cref="Closed"/>.
        /// </summary>
        /// <exception cref="ArgumentException"><paramref name="request"/> is the default value.</exception>
        RequestId Show(in TextEntryRequest request);

        /// <summary>
        /// Gives back a request of <see cref="Show"/> whose answer the caller no longer waits for.
        /// The window stays open until the player closes it, and the adapter drops its answer.
        /// The call starts no work. A second abandon of the same request does nothing, and so does an abandon
        /// of a request that has its answer, of an unknown request and of <see cref="RequestId.None"/>.
        /// </summary>
        void Abandon(RequestId request);

        /// <summary>
        /// A window closed, or it could not open. Raised once for each request that
        /// the caller did not give back. A player who closes the window with no
        /// text gives <see cref="PlatformStatus.Canceled"/>, which is not an error.
        /// </summary>
        event Action<RequestId, TextEntryResult>? Closed;
    }
}

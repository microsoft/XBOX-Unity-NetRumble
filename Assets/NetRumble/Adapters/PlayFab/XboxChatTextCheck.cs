// The PlayFab adapter's check of chat text, with the string verification of XBOX services.
// Ported from Godot NetRumble moderation_service.gd.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Chat;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.Xbox;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// The PlayFab adapter's check of chat text (<see cref="IChatTextCheck"/>) with the string verification of
    /// XBOX services (<see cref="XboxStringVerifier"/>), for each typed text before the PlayFab adapter sends it,
    /// and for each received text before the game shows it, as the XBOX rules for text chat ask.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Fail closed.</b> A text passes only when XBOX services answered that it is acceptable.
    /// A check that cannot start, or that gives no answer, ends with
    /// <see cref="KitErrorCode.TextCheckFailed"/>, so the PlayFab adapter neither sends nor shows the text.
    /// </para>
    /// <para>
    /// The PlayFab adapter runs one check at a time, on the main thread, and calls no member of the check from another
    /// place. The check makes the one string of the text in <see cref="Start"/>, as the PlayFab adapter asks,
    /// and calls nothing of the PlayFab adapter. A late answer after <see cref="Release"/> changes nothing.
    /// The text comes from a player: the check never writes it to a log.
    /// </para>
    /// </remarks>
    public sealed class XboxChatTextCheck : IChatTextCheck
    {
        private readonly XboxStringVerifier _verifier;

        /// <param name="verifier">The string verification of XBOX services.</param>
        /// <exception cref="ArgumentNullException"><paramref name="verifier"/> is null.</exception>
        public XboxChatTextCheck(XboxStringVerifier verifier)
        {
            _verifier = verifier ?? throw new ArgumentNullException(nameof(verifier));
        }

        /// <inheritdoc />
        public bool IsFinished => _verifier.IsFinished;

        /// <inheritdoc />
        public KitResult Start(ReadOnlySpan<char> text)
            => _verifier.Start(CreateString(text)).Succeeded ? KitResult.Success : NoAnswer();

        /// <inheritdoc />
        public KitResult ReadVerdict(out bool acceptable)
        {
            if (_verifier.ReadAnswer(out acceptable).Succeeded)
            {
                return KitResult.Success;
            }

            acceptable = false;
            return NoAnswer();
        }

        /// <inheritdoc />
        public void Release() => _verifier.Release();

        // A check that gives no answer holds the text back.
        private static KitResult NoAnswer() => KitResult.Failure(KitErrorCode.TextCheckFailed);

        // The string verification of XBOX services takes the text only as a string.
        private static string CreateString(ReadOnlySpan<char> text) => new string(text);
    }
}

using System;
using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Chat
{
    /// <summary>
    /// The game's check of chat text. The <see cref="PlayerChat"/> asks it about each typed text
    /// before it sends the text, and about each received text before it gives the text to the game.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A game for Xbox implements it with the string verification of Xbox services, through Unity's GDK package,
    /// as Godot NetRumble does with <c>verify_string_async</c>. The check fails closed: a text that the check refuses,
    /// or that it cannot check, is not sent and not shown.
    /// In the Editor and in development builds, <c>DevelopmentChatTextCheck</c> is a check for development only.
    /// </para>
    /// <para>
    /// The chat runs one check at a time, on the main thread, during its pump or during
    /// <see cref="PlayerChat.SendText"/>. It calls <see cref="Start"/>, reads <see cref="IsFinished"/> once each frame,
    /// reads the answer with <see cref="ReadVerdict"/>, and then calls <see cref="Release"/>. It also calls
    /// <see cref="Release"/> to drop a check that took too long, that a send of the local player comes before,
    /// or that belongs to an ended session. A check that finishes in <see cref="Start"/> answers in the same frame.
    /// </para>
    /// <para>
    /// The members must not throw. When one throws, the chat logs fixed text with the HRESULT of the exception,
    /// never the text of the exception. It ends the check with <see cref="KitErrorCode.TextCheckFailed"/>,
    /// so it neither sends nor shows the text, and it calls <see cref="Release"/>.
    /// The chat logs only the first exception. It counts the later ones and logs their number when the chat shuts down.
    /// </para>
    /// <para>
    /// The members (<see cref="Start"/>, <see cref="IsFinished"/>, <see cref="ReadVerdict"/> and
    /// <see cref="Release"/>) must not call the PlayFab adapter at all: not the <see cref="PlayerChat"/>,
    /// not the <see cref="PartyOwner"/> and not the <see cref="Runtime.KitRuntime"/>. While the chat calls a member,
    /// each chat command returns <see cref="KitErrorCode.InvalidState"/> and changes nothing,
    /// and the chat's pump does nothing. A call into the Party owner or the runtime can still end the chat's text work.
    /// Then the chat drops the text that the member checks. It calls <see cref="Release"/> only once for the check,
    /// and it never shows a text that the check did not accept. The one exception to the rule:
    /// a member may cancel the operation of the send that it checks. Then the chat does not send the text.
    /// </para>
    /// <para>
    /// The members run in steady state, so allocate nothing in them that runs each frame.
    /// A call into the GDK can need a string, for example: then make it once in <see cref="Start"/>,
    /// never in <see cref="IsFinished"/>. The PlayFab adapter does not wait for the work of the check at shutdown.
    /// Keep the check safe when its answer comes after <see cref="Release"/>, or after the shutdown.
    /// </para>
    /// </remarks>
    public interface IChatTextCheck
    {
        /// <summary>
        /// Gets a value that is true when the running check has an answer. It is false when no check runs.
        /// </summary>
        bool IsFinished
        {
            [HotPath]
            get;
        }

        /// <summary>
        /// Starts a check of a text.
        /// </summary>
        /// <param name="text">The text. It is valid only during the call, so copy what you keep.</param>
        /// <returns>
        /// Success, or a failure. After a failure, no check runs, and the chat does not send or show the text.
        /// </returns>
        [HotPath]
        KitResult Start(ReadOnlySpan<char> text);

        /// <summary>
        /// Reads the answer of the finished check. It changes nothing.
        /// </summary>
        /// <param name="acceptable">True when the text may be sent and shown.
        /// False when the check refused the text, or when the call failed.</param>
        /// <returns>
        /// Success when the check answered, or the failure of the check.
        /// A failure means that the check gave no answer. The chat then does not send or show the text.
        /// </returns>
        [HotPath]
        KitResult ReadVerdict(out bool acceptable);

        /// <summary>
        /// Ends the check, so that the next check can start.
        /// </summary>
        /// <remarks>
        /// A check that has not finished may go on, and its answer is dropped.
        /// </remarks>
        [HotPath]
        void Release();
    }
}

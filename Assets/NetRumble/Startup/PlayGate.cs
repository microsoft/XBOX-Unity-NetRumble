// The play gate: every play mode starts through it, and it starts a mode only for a player whose saves are ready. Godot
// NetRumble starts play only for a ready account in net_manager.gd and services.gd.
#nullable enable

using System;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Screens;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Menus;
using NetRumble.Text;

namespace NetRumble.Startup
{
    /// <summary>
    /// The play gate. Every play mode of the main menu starts through it,
    /// in every build, and it starts a mode only for a player whose saves have loaded.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Play starts only after the saves have loaded, as in Godot NetRumble, so no match runs without
    /// the player's saves. The online account signs a player in only
    /// after the player's XBOX saves have loaded, and its saves stay ready while they are bound to that player.
    /// </para>
    /// <para>
    /// For a player without ready saves, the gate starts nothing. Over the main menu it shows the message that this
    /// build does not have the feature, and the main menu stays. Its outcome line names the mode and the reason.
    /// </para>
    /// </remarks>
    internal sealed class PlayGate
    {
        private readonly SignInServices _signIn;
        private readonly ScreenStack _stack;

        /// <param name="signIn">The ways to sign in, which tell whether the saves of a player are ready.</param>
        /// <param name="stack">The screens, for the message of a mode that does not start.</param>
        public PlayGate(SignInServices signIn, ScreenStack stack)
        {
            _signIn = signIn ?? throw new ArgumentNullException(nameof(signIn));
            _stack = stack ?? throw new ArgumentNullException(nameof(stack));
        }

        /// <summary>A play mode whose start goes through the gate.</summary>
        /// <param name="name">The name of the mode, which its row shows.</param>
        /// <param name="group">Where the main menu shows the row of the mode.</param>
        /// <param name="connection">The connection that the mode needs.
        /// An online mode runs the one online entry check of its flow.</param>
        /// <param name="start">Starts the mode for a player with ready saves,
        /// or null when this build cannot start the mode.</param>
        public PlayMode Mode(
            TextId name,
            PlayModeGroup group,
            PlayModeConnection connection,
            Action<PlatformUser>? start) => start is null
            ? PlayMode.Unavailable(name, group, connection)
            : PlayMode.Available(name, group, connection, player => Start(name, player, start));

        /// <summary>
        /// Starts a mode through the gate, as the row of the main menu does: for a player with ready saves, it writes
        /// the line of the gate and starts the mode; for another player, it shows why the mode does not start.
        /// </summary>
        /// <param name="name">The name of the mode, for the line and the message.</param>
        /// <param name="player">The player who starts the mode.</param>
        /// <param name="start">Starts the mode for that player.</param>
        public void Start(TextId name, PlatformUser player, Action<PlatformUser> start)
        {
            if (_signIn.HasReadySaves(player))
            {
                PlatformOutcomes.PlayGatePassed(name);
                start(player);
                return;
            }

            PlatformOutcomes.PlayGateRefused(name);

            // The only choice is Back, and the stack then gives the focus back to the row.
            if (FailureMessages.TryFor(PlatformStatus.Unavailable, out var notInThisBuild))
            {
                _stack.Push(new FailureNotice(name, notInThisBuild, _ => { }));
            }
        }
    }
}

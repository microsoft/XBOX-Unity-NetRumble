// The presence of the signed-in player's controller: from the controllers paired with the XBOX user, or from gamepads.
// Ported from Godot NetRumble device_service.gd.
#nullable enable

using System;
using NetRumble.Adapters.Xbox;
using NetRumble.Game.Input;
using NetRumble.Platform;
using NetRumble.Platform.Identity;

namespace NetRumble.Startup
{
    /// <summary>
    /// The presence of the signed-in player's controller. It tells when the player's last
    /// controller goes away, and when a controller comes back.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Two sources, one answer.</b> On a console, the system pairs controllers with the XBOX
    /// user, and that pairing belongs to the player: another player's controller that goes away
    /// is not this player's problem. Once the system has reported a pairing of the online
    /// player's XBOX user, that answer wins. Until then, the connected gamepads stand in, as on a PC.
    /// </para>
    /// <para>
    /// <b>Changes only.</b> The answer at the sign-in is the start, and it raises nothing, so a PC
    /// with only a keyboard never shows the notice. A change of the player starts again. A player
    /// who signs out has lost nothing.
    /// </para>
    /// <para>
    /// A lost controller pauses nothing, in every mode. The notice over every screen
    /// (<c>ControllerNotice</c>) reads this presence, and each change writes its line
    /// (<c>ControllerOutcomes</c>). Call <see cref="Update"/> once a frame on the main thread,
    /// after the update of the sign-in services.
    /// </para>
    /// </remarks>
    internal sealed class ControllerWatch : IControllerPresence
    {
        private readonly SignInServices _signIn;
        private readonly XboxUsers _xboxUsers;
        private PlatformUser? _player;
        private bool _hasController;
        private bool _lost;

        /// <param name="signIn">The ways to sign in, which tell who is signed in.</param>
        /// <param name="xboxUsers">The XBOX user, whose controllers the system pairs.</param>
        public ControllerWatch(SignInServices signIn, XboxUsers xboxUsers)
        {
            _signIn = signIn ?? throw new ArgumentNullException(nameof(signIn));
            _xboxUsers = xboxUsers ?? throw new ArgumentNullException(nameof(xboxUsers));
        }

        /// <inheritdoc />
        public event Action? Changed;

        /// <inheritdoc />
        public bool IsControllerLost => _lost;

        /// <summary>
        /// Reads both sources, and raises <see cref="Changed"/> when
        /// the player loses the last controller or gets one back.
        /// </summary>
        public void Update()
        {
            var player = _signIn.SignedInPlayer;

            if (!ReferenceEquals(player, _player))
            {
                // A new player starts from what that player has now, and nothing is lost yet.
                _player = player;
                _hasController = player is not null && HasController(player);
                SetLost(false);
                return;
            }

            if (player is null)
            {
                return;
            }

            var hasController = HasController(player);

            if (hasController == _hasController)
            {
                return;
            }

            _hasController = hasController;
            SetLost(!hasController);
        }

        /// <summary>The answer of the source that counts for <paramref name="player"/>.</summary>
        private bool HasController(PlatformUser player)
        {
            if (ReferenceEquals(player, _signIn.Online.CurrentUser))
            {
                switch (_xboxUsers.ControllerPairing)
                {
                    case ControllerPairing.HasController:
                        return true;

                    case ControllerPairing.NoController:
                        return false;
                }
            }

            return ConnectedGamepads.Any;
        }

        private void SetLost(bool lost)
        {
            if (lost == _lost)
            {
                return;
            }

            _lost = lost;
            ControllerOutcomes.PresenceChanged(lost);
            Changed?.Invoke();
        }
    }
}

// The gamepads that the Input System has connected now, for the controller presence of the player on PC.
#nullable enable

using UnityEngine.InputSystem;

namespace NetRumble.Game.Input
{
    /// <summary>The gamepads that the Input System has connected now.</summary>
    /// <remarks>
    /// The Input System removes a gamepad from its list when the gamepad disconnects, so the list
    /// holds only connected gamepads. A PC has no pairing of controllers with an account, so the
    /// presence of the player's controller counts these gamepads there. Read it on the main thread.
    /// </remarks>
    public static class ConnectedGamepads
    {
        /// <summary>True while at least one gamepad is connected.</summary>
        public static bool Any => Gamepad.all.Count > 0;
    }
}

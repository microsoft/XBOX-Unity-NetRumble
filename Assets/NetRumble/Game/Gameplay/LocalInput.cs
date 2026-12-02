// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Game/Gameplay/LocalInput.cs at ff49202 (MIT).
// Ported from Godot NetRumble project.godot.
#nullable enable

using System;
using NetRumble.Game.Input;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using CoreVector2 = System.Numerics.Vector2;
using UnityVector2 = UnityEngine.Vector2;

namespace NetRumble.Game.Gameplay
{
    /// <summary>
    /// Turns the local player's Match actions and the mouse pointer into the inputs that the
    /// simulation and the reticle read. Replaces Godot's <c>Input.get_vector</c> and the other
    /// action reads of Godot's local ship.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The bindings are Godot's, in <see cref="GameInputActions.MatchActions"/>: fly with W, A,
    /// S, D or the left stick; aim and fire with the arrow keys or the right stick; drop a
    /// mine with Space or the right trigger; hold the left mouse button to aim and fire at
    /// the pointer.
    /// </para>
    /// <para>
    /// <b>Godot's vector, not MonoGame's.</b> Each direction of the move and fire actions is
    /// the strongest of its bindings, so a key and a stick add up per direction. The vector
    /// then gets Godot's round dead zone, and the length past the dead zone is scaled back to
    /// 0 to 1. MonoGame used the keys or the stick, and kept the length as it was.
    /// </para>
    /// <para>
    /// <b>Raw sticks.</b> The Input System gives gamepad sticks a dead zone of its own. The
    /// Match actions read their controls raw (<see cref="RawValueProcessor"/>), so only
    /// Godot's dead zones apply. Godot's y axis points down, as the simulation's does, and the
    /// Input System's points up, so y changes sign.
    /// </para>
    /// <para>
    /// <b>Mine deploy is a level.</b> The press edge comes from <c>ShipInput</c>, as in
    /// Godot. A tap that starts and ends inside one frame is kept until the next simulation
    /// step, so a quick tap is not lost.
    /// </para>
    /// <para>
    /// <b>The pointer comes from the mouse.</b> Where the mouse points, and whether the mouse
    /// or a gamepad is in use, are facts about the devices, not actions of the player, so no
    /// binding applies to them.
    /// </para>
    /// <para>
    /// The code that owns the actions turns the Match map on. While the map is off, the
    /// actions read as no input.
    /// </para>
    /// <para>
    /// <b>A popup holds the input.</b> While a screen covers the match, such as the game menu,
    /// the menu reads the keys and the ship reads none, because the two maps share keys: the
    /// arrows move the focus, and Space presses a row. When the popup closes, a held mine or
    /// aim input counts only after it is let go.
    /// </para>
    /// </remarks>
    internal sealed class LocalInput
    {
        /// <summary>The dead zone of the move and fire actions.</summary>
        private const float Deadzone = 0.2f;

        /// <summary>The mine action counts as held from this value on: Godot's dead zone of the action.</summary>
        private const float MineTriggerPoint = 0.5f;

        /// <summary>
        /// A stick past this value hands the pointer back from the mouse to the gamepad, as in
        /// MonoGame NetRumble.
        /// </summary>
        private const float DeviceSwitchPoint = 0.5f;

        private readonly GameInputActions.MatchActions _actions;
        private bool _minePressPending;
        private bool _held;
        private int _releasedOnFrame = -1;
        private bool _mineWaitsForRelease;
        private bool _aimWaitsForRelease;

        /// <param name="actions">The local player's Match actions.</param>
        public LocalInput(GameInputActions.MatchActions actions)
        {
            _actions = actions ?? throw new ArgumentNullException(nameof(actions));
        }

        /// <summary>The move vector, with a length of at most 1, y down.</summary>
        public CoreVector2 Movement { get; private set; }

        /// <summary>The fire vector, with a length of at most 1, y down. Zero holds fire.</summary>
        public CoreVector2 Fire { get; private set; }

        /// <summary>True while the mine input is held, or once after a press inside one frame.</summary>
        public bool DeployMineHeld { get; private set; }

        /// <summary>True while the aim action is held, the left mouse button by default: the aim gesture.</summary>
        public bool AimHeld { get; private set; }

        /// <summary>True when the mouse was the last pointing device in use.</summary>
        public bool MouseIsActiveDevice { get; private set; }

        /// <summary>The pointer in screen pixels, or null when there is no mouse.</summary>
        public UnityVector2? Pointer { get; private set; }

        /// <summary>Reads the actions and the pointer for this frame.</summary>
        public void Sample()
        {
            var mouse = Mouse.current;
            Pointer = mouse?.position.ReadValue();
            UpdateActiveDevice(mouse, Gamepad.current);

            if (_held || _releasedOnFrame == UnityEngine.Time.frameCount)
            {
                Movement = CoreVector2.Zero;
                Fire = CoreVector2.Zero;
                DeployMineHeld = false;
                AimHeld = false;
                return;
            }

            Movement = ActionVector(_actions.Move.ReadValue<UnityVector2>());
            Fire = ActionVector(_actions.Fire.ReadValue<UnityVector2>());

            var mineHeld = IsMineHeld();
            _mineWaitsForRelease &= mineHeld;

            if (_mineWaitsForRelease)
            {
                DeployMineHeld = false;
            }
            else
            {
                _minePressPending |= _actions.DeployMine.WasPressedThisFrame();
                DeployMineHeld = mineHeld || _minePressPending;
            }

            var aimHeld = _actions.AimAtPointer.IsPressed();
            _aimWaitsForRelease &= aimHeld;
            AimHeld = aimHeld && !_aimWaitsForRelease;
        }

        /// <summary>Holds the input: until <see cref="Release"/>, every action reads as no input.</summary>
        public void Hold()
        {
            _held = true;
            _minePressPending = false;
        }

        /// <summary>
        /// Lets the input through again. A mine or aim input that is still held counts only after it is let go,
        /// so the press that closed a popup, such as Space on a menu row, does not also act in the match.
        /// </summary>
        public void Release()
        {
            if (!_held)
            {
                return;
            }

            _held = false;
            _releasedOnFrame = UnityEngine.Time.frameCount;
            _mineWaitsForRelease = true;
            _aimWaitsForRelease = true;
        }

        /// <summary>Clears the held tap once a simulation step has read it.</summary>
        public void OnStepConsumed()
        {
            if (_minePressPending)
            {
                _minePressPending = false;
                DeployMineHeld = IsMineHeld();
            }
        }

        /// <summary>
        /// Godot's <c>Input.get_vector</c>: the round dead zone, then the length past it scaled
        /// back to 0 to 1, and never longer than 1.
        /// </summary>
        /// <param name="strongest">The strongest raw value of each direction, y up.</param>
        private static CoreVector2 ActionVector(UnityVector2 strongest)
        {
            var vector = new CoreVector2(strongest.x, -strongest.y);
            var length = vector.Length();

            if (length <= Deadzone)
            {
                return CoreVector2.Zero;
            }

            if (length > 1.0f)
            {
                return vector / length;
            }

            return vector * ((length - Deadzone) / (1.0f - Deadzone) / length);
        }

        private static bool AnyButtonPressed(Gamepad gamepad)
            => gamepad.buttonSouth.isPressed
                || gamepad.buttonEast.isPressed
                || gamepad.buttonWest.isPressed
                || gamepad.buttonNorth.isPressed
                || gamepad.leftShoulder.isPressed
                || gamepad.rightShoulder.isPressed
                || gamepad.leftStickButton.isPressed
                || gamepad.rightStickButton.isPressed
                || gamepad.startButton.isPressed
                || gamepad.selectButton.isPressed
                || gamepad.dpad.up.isPressed
                || gamepad.dpad.down.isPressed
                || gamepad.dpad.left.isPressed
                || gamepad.dpad.right.isPressed;

        private static bool ButtonChanged(ButtonControl button)
            => button.wasPressedThisFrame || button.wasReleasedThisFrame;

        /// <summary>The strongest binding of the mine action, against Godot's dead zone.</summary>
        private bool IsMineHeld() => _actions.DeployMine.ReadValue<float>() >= MineTriggerPoint;

        /// <summary>
        /// The mouse takes the pointer when it moves or a button changes; the gamepad takes it
        /// back when a stick leaves the switch point or a button is down. Using neither keeps
        /// the last device (MonoGame <c>UiInput.UpdateActiveDevice</c>).
        /// </summary>
        private void UpdateActiveDevice(Mouse? mouse, Gamepad? gamepad)
        {
            if (mouse != null
                && (mouse.delta.ReadValue() != UnityVector2.zero
                    || ButtonChanged(mouse.leftButton)
                    || ButtonChanged(mouse.rightButton)
                    || ButtonChanged(mouse.middleButton)))
            {
                MouseIsActiveDevice = true;
                return;
            }

            if (gamepad is null)
            {
                return;
            }

            // Raw, as the Match actions read the sticks.
            var leftStick = gamepad.leftStick.ReadUnprocessedValue();
            var rightStick = gamepad.rightStick.ReadUnprocessedValue();
            var stickMoved = MathF.Abs(leftStick.x) > DeviceSwitchPoint
                || MathF.Abs(leftStick.y) > DeviceSwitchPoint
                || MathF.Abs(rightStick.x) > DeviceSwitchPoint
                || MathF.Abs(rightStick.y) > DeviceSwitchPoint;

            if (stickMoved || AnyButtonPressed(gamepad))
            {
                MouseIsActiveDevice = false;
            }
        }
    }
}

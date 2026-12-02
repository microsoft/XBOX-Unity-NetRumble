// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Objects/ShipInput.cs at ff49202 (MIT).
// Ported from Godot NetRumble ship_input.gd.
#nullable enable

using System;
using System.Numerics;

namespace NetRumble.Core.Objects
{
    /// <summary>
    /// Per-ship input state, ported from <c>scripts/gameplay/ship_input.gd</c>.
    /// </summary>
    /// <remarks>
    /// The local ship gets its input as already-resolved input actions from the Unity layer;
    /// remote ships and bots receive theirs through <see cref="UpdateRemoteInput"/>. Movement
    /// and fire are expressed in screen space where up is -Y.
    /// </remarks>
    public sealed class ShipInput
    {
        /// <summary>
        /// Legitimate input is an analog stick (at most 1) plus un-normalised digital keys
        /// (at most the square root of 2); anything past this bound is treated as synthetic
        /// and clamped.
        /// </summary>
        public const float MaxInputMagnitude = 4.0f;

        /// <summary>
        /// Seconds the authority keeps acting on a remote player's last input before treating
        /// them as idle. Input arrives on an unreliable channel, so silence means the peer
        /// stalled or dropped.
        /// </summary>
        public const float RemoteInputTimeout = 1.0f;

        /// <summary>
        /// Godot's <c>is_zero_approx</c> epsilon. It tests each component, which is not the
        /// same as testing the vector's length.
        /// </summary>
        private const float ZeroEpsilon = 1e-6f;

        private bool _canDeployMine = true;
        private int _lastRemoteInputSequence;
        private float _timeSinceRemoteInput;

        internal ShipInput()
        {
        }

        public Vector2 MovementDirection { get; private set; }

        public Vector2 FireDirection { get; private set; }

        public bool DeployMinePressed { get; private set; }

        /// <summary>
        /// True while the last local frame aimed with the mouse rather than the right stick
        /// or the fire keys. The reticle reads this to decide whether to draw itself.
        /// </summary>
        public bool UsingMouseAim { get; private set; }

        /// <summary>
        /// Applies this step's local input actions.
        /// </summary>
        /// <param name="deployMineHeld">
        /// Whether the deploy-mine action is held. The press edge is derived here so the rule
        /// stays with the rest of the input model.
        /// </param>
        /// <param name="mouseAim">
        /// The world-space direction from this ship to the cursor while the player holds the
        /// mouse to aim, or zero otherwise. Mouse aim wins over the stick when present.
        /// </param>
        internal void ProcessLocalInput(Vector2 movement, Vector2 fire, bool deployMineHeld, Vector2 mouseAim)
        {
            // Deploy-mine is a one-step event: cleared each step so it is true only on the
            // press edge, otherwise a single press would deploy mines forever.
            DeployMinePressed = false;

            MovementDirection = movement;

            UsingMouseAim = !IsZeroApprox(mouseAim);
            FireDirection = UsingMouseAim ? mouseAim : fire;

            if (deployMineHeld)
            {
                if (_canDeployMine)
                {
                    DeployMinePressed = true;
                    _canDeployMine = false;
                }
            }
            else
            {
                _canDeployMine = true;
            }
        }

        /// <summary>Applies input received for a remote player or chosen by a bot.</summary>
        /// <remarks>
        /// Remote input is attacker-controlled. A non-finite vector would reach the velocity
        /// clamp as infinity, where infinity times (max / infinity) yields NaN and poisons
        /// every snapshot built from it, so the packet is dropped rather than applied.
        /// </remarks>
        internal void UpdateRemoteInput(Vector2 movement, Vector2 fire, bool deploy, int sequence)
        {
            if (!IsFinite(movement) || !IsFinite(fire))
            {
                return;
            }

            if (sequence > _lastRemoteInputSequence)
            {
                MovementDirection = ClampMagnitude(movement);
                FireDirection = ClampMagnitude(fire);
                _lastRemoteInputSequence = sequence;
                _timeSinceRemoteInput = 0.0f;
            }

            DeployMinePressed = DeployMinePressed || deploy;
        }

        /// <summary>
        /// Ages the last input received for a remote player and drops it once the peer has
        /// gone quiet. Called by the authority for every ship it does not own locally.
        /// </summary>
        internal void TickRemoteInput(float delta)
        {
            if (IsZeroApprox(MovementDirection) && IsZeroApprox(FireDirection))
            {
                return;
            }

            _timeSinceRemoteInput += delta;

            if (_timeSinceRemoteInput >= RemoteInputTimeout)
            {
                MovementDirection = Vector2.Zero;
                FireDirection = Vector2.Zero;
            }
        }

        /// <summary>
        /// Clears everything a respawning ship must not inherit from its last life.
        /// </summary>
        /// <remarks>
        /// The remote input sequence is deliberately left alone: rewinding the receiver's
        /// counter would make every packet still in flight look newer than it is.
        /// </remarks>
        internal void Reset()
        {
            MovementDirection = Vector2.Zero;
            FireDirection = Vector2.Zero;
            UsingMouseAim = false;
            _timeSinceRemoteInput = 0.0f;
            ResetMineInput();
        }

        internal void ResetMineInput()
        {
            DeployMinePressed = false;
            _canDeployMine = true;
        }

        private static bool IsFinite(Vector2 value) => float.IsFinite(value.X) && float.IsFinite(value.Y);

        private static bool IsZeroApprox(Vector2 value)
            => MathF.Abs(value.X) < ZeroEpsilon && MathF.Abs(value.Y) < ZeroEpsilon;

        private static Vector2 ClampMagnitude(Vector2 value)
        {
            var lengthSquared = value.LengthSquared();

            return lengthSquared <= MaxInputMagnitude * MaxInputMagnitude
                ? value
                : value * (MaxInputMagnitude / MathF.Sqrt(lengthSquared));
        }
    }
}

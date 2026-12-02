// Ported from XBOX-Godot-NetRumble scenes/gameplay/entities/ship.tscn
// and scripts/gameplay/objects/ship.gd at 6db9e8e (MIT).
#nullable enable

using System;
using NetRumble.Core.Objects;
using NetRumble.Game.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using GameObject = UnityEngine.GameObject;

namespace NetRumble.Game.Gameplay
{
    /// <summary>
    /// The ribbon behind a ship: its last positions, fading to nothing at the tail. MonoGame
    /// NetRumble has no contrail.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The points are world positions, kept once for each simulation step, as Godot's
    /// <c>Ship.tick</c> keeps them. So the ribbon stays where the ship has been. The ribbon
    /// hides while the ship is down or the simulation is stopped, as in Godot, and it starts
    /// again when the ship spawns.
    /// </para>
    /// <para>
    /// <b>Godot's intent, not its result.</b> Godot's ship script gives the ribbon the ship
    /// colour at alpha 0.85, and alpha 0 under the cloak. But <c>ship.tscn</c> also sets a
    /// <c>gradient</c>, and Godot's Line2D does not use <c>default_color</c> when a gradient
    /// is set. So Godot draws a white ribbon that still shows a cloaked ship. This contrail
    /// draws what the script asks for.
    /// </para>
    /// </remarks>
    internal sealed class ShipContrail : IDisposable
    {
        private const float Width = 14.0f;

        /// <summary>The width at the tail, as a fraction of <see cref="Width"/>.</summary>
        private const float TailWidth = 0.05f;

        private const float HeadAlpha = 0.85f;

        /// <summary>
        /// A step longer than this is a spawn or a teleport, not flight: the fastest ship
        /// moves about 10 units in one step.
        /// </summary>
        private const float JumpDistance = 200.0f;

        private readonly LineRenderer _line;
        private readonly Vector3[] _points = new Vector3[Ship.ContrailPoints];
        private int _count;
        private bool _wasActive;
        private bool _wasRunning;

        public ShipContrail(Transform parent, Material material, Color shipColor)
        {
            var host = new GameObject("Contrail");
            host.transform.SetParent(parent, false);

            _line = host.AddComponent<LineRenderer>();
            _line.sharedMaterial = material;
            _line.sortingOrder = DrawOrder.Contrails;
            _line.useWorldSpace = true;
            _line.positionCount = 0;
            _line.widthMultiplier = Width;

            // Godot's curve points have zero tangents, as these keys do.
            _line.widthCurve =
                new AnimationCurve(new Keyframe(0.0f, TailWidth, 0.0f, 0.0f), new Keyframe(1.0f, 1.0f, 0.0f, 0.0f));

            // The first point is the oldest, so the ramp runs from the tail to the head.
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(shipColor, 0.0f), new GradientColorKey(shipColor, 1.0f) },
                new[] { new GradientAlphaKey(0.0f, 0.0f), new GradientAlphaKey(HeadAlpha, 1.0f) });
            _line.colorGradient = gradient;

            // Godot's round joints and caps.
            _line.numCornerVertices = 4;
            _line.numCapVertices = 4;
            _line.shadowCastingMode = ShadowCastingMode.Off;
            _line.receiveShadows = false;
            _line.enabled = false;
        }

        /// <summary>Keeps the ship's position as a new point. Call it after each simulation step.</summary>
        public void Step(Ship ship)
        {
            // Godot clears the points when the ship starts: at a spawn, and at the
            // start of the round, which places the ships while the simulation is stopped.
            var restarted = (ship.IsActive && !_wasActive) || (ship.SimulationRunning && !_wasRunning);
            _wasActive = ship.IsActive;
            _wasRunning = ship.SimulationRunning;

            if (!ship.IsActive || !ship.SimulationRunning)
            {
                return;
            }

            var position = CoreSpace.ToUnity(ship.Position);

            if (restarted || (_count > 0 && Vector3.Distance(position, _points[_count - 1]) > JumpDistance))
            {
                _count = 0;
            }

            if (_count > 0 && Vector3.Distance(position, _points[_count - 1]) < Ship.ContrailMinStep)
            {
                return;
            }

            if (_count == _points.Length)
            {
                Array.Copy(_points, 1, _points, 0, _count - 1);
                _count--;
            }

            _points[_count++] = position;
            _line.positionCount = _count;

            for (var i = 0; i < _count; i++)
            {
                _line.SetPosition(i, _points[i]);
            }
        }

        /// <summary>Shows the ribbon while the ship flies uncloaked.</summary>
        public void Draw(Ship ship)
        {
            _line.enabled = ship.IsActive && ship.SimulationRunning && !ship.IsUntargetable() && _count >= 2;
        }

        public void Hide() => _line.enabled = false;

        public void Dispose()
        {
            if (_line != null)
            {
                UnityEngine.Object.Destroy(_line.gameObject);
            }
        }
    }
}

// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Game/Gameplay/AimReticle.cs at ff49202 (MIT).
#nullable enable

using System;
using NetRumble.Core;
using NetRumble.Game.Content;
using NetRumble.Game.Rendering;
using UnityEngine;
using CoreVector2 = System.Numerics.Vector2;

namespace NetRumble.Game.Gameplay
{
    /// <summary>
    /// The mouse aiming reticle, drawn in world space. Ported from Godot's
    /// <c>scripts/gameplay/aim_reticle.gd</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It sits on the world point that the shots fly towards, so it moves with the world, not
    /// with the screen. It is drawn from quads of the white texture, so it needs no art. Its
    /// look is in <see cref="AimReticleConst"/>, in the game core.
    /// </para>
    /// <para>
    /// It follows the device in use: the mouse shows it, and a gamepad hides it. The system
    /// pointer hides while the reticle shows, and comes back when it does not, also when the
    /// match ends.
    /// </para>
    /// </remarks>
    internal sealed class AimReticle : IDisposable
    {
        /// <summary>Segments in the ring: Godot's <c>draw_arc</c> point count.</summary>
        private const int RingSegments = 48;

        private const int TickCount = 4;

        private readonly QuadMesh _mesh;
        private CoreVector2 _position;
        private bool _visible;
        private bool _firing;
        private float _ringScale = 1.0f;
        private float _spinDegrees;

        public AimReticle(GameContent content, Transform parent)
        {
            _mesh = new QuadMesh(
                "Aim Reticle",
                parent,
                new QuadLayer(content.QuadMaterial(Texture2D.whiteTexture, QuadBlend.Normal), DrawOrder.Reticle),
                RingSegments + 1 + TickCount);
        }

        /// <summary>True while the reticle draws and the system pointer is hidden.</summary>
        public bool IsVisible => _visible;

        /// <summary>Samples this frame's pointer.</summary>
        /// <param name="cursor">The pointer in core space, or null when there is no mouse.</param>
        /// <param name="mouseIsActiveDevice">Whether the mouse was the last pointing device in use.</param>
        /// <param name="firing">Whether the aim button is held.</param>
        public void Update(CoreVector2? cursor, bool mouseIsActiveDevice, bool firing, float delta)
        {
            _visible = mouseIsActiveDevice && cursor.HasValue;
            Cursor.visible = !_visible;

            if (!_visible || !(cursor is { } position))
            {
                return;
            }

            _position = position;
            _firing = firing;

            // Godot's lerpf with a weight scaled by delta, kept as Godot has it.
            var target = _firing ? AimReticleConst.FiringScale : 1.0f;
            _ringScale = Mathf.Lerp(_ringScale, target, Mathf.Clamp01(AimReticleConst.ScaleSmoothing * delta));

            if (_firing)
            {
                _spinDegrees = (_spinDegrees + (AimReticleConst.FiringSpin * delta)) % 360.0f;
            }
        }

        /// <summary>Writes the ring, the centre dot and the four ticks.</summary>
        public void Draw()
        {
            _mesh.Clear();

            if (_visible)
            {
                Color32 color = CoreSpace.ToColor32(_firing ? AimReticleConst.FiringColor : AimReticleConst.IdleColor);
                var ringRadius = AimReticleConst.Radius * _ringScale;

                DrawRing(ringRadius, color);
                DrawDot(color);
                DrawTicks(ringRadius, color);
            }

            _mesh.Upload();
        }

        /// <summary>Gives the system pointer back.</summary>
        public void Dispose()
        {
            Cursor.visible = true;
            _mesh.Dispose();
        }

        private void DrawRing(float radius, Color32 color)
        {
            var step = MathF.PI * 2.0f / RingSegments;
            var previous = _position + new CoreVector2(radius, 0.0f);

            for (var i = 1; i <= RingSegments; i++)
            {
                var angle = step * i;
                var next = _position + new CoreVector2(radius * MathF.Cos(angle), radius * MathF.Sin(angle));
                DrawLine(previous, next, color);
                previous = next;
            }
        }

        /// <summary>
        /// The centre dot, as a small square: at this size it looks the same as Godot's
        /// <c>draw_circle</c>.
        /// </summary>
        private void DrawDot(Color32 color)
        {
            var centre = CoreSpace.ToUnity(_position);
            var radius = AimReticleConst.CenterDotRadius;
            _mesh.AddRect(new Rect(centre.x - radius, centre.y - radius, radius * 2.0f, radius * 2.0f), color);
        }

        private void DrawTicks(float ringRadius, Color32 color)
        {
            var spin = _spinDegrees * Mathf.Deg2Rad;

            for (var index = 0; index < TickCount; index++)
            {
                var angle = spin + (MathF.PI * 2.0f * index / TickCount);
                var direction = new CoreVector2(MathF.Cos(angle), MathF.Sin(angle));

                DrawLine(
                    _position + (direction * (ringRadius + AimReticleConst.TickGap)),
                    _position + (direction * (ringRadius + AimReticleConst.TickGap + AimReticleConst.TickLength)),
                    color);
            }
        }

        /// <summary>
        /// A quad as long as the segment and <see cref="AimReticleConst.LineWidth"/> wide, centred on it.
        /// </summary>
        private void DrawLine(CoreVector2 from, CoreVector2 to, Color32 color)
        {
            var start = CoreSpace.ToUnity(from);
            var end = CoreSpace.ToUnity(to);
            var delta = end - start;
            var length = delta.magnitude;

            if (length <= 0.0f)
            {
                return;
            }

            var centre = (start + end) * 0.5f;
            _mesh.Add(
                new Vector2(centre.x, centre.y),
                new Vector2(length * 0.5f, AimReticleConst.LineWidth * 0.5f),
                new Vector2(delta.x / length, delta.y / length),
                color);
        }
    }
}

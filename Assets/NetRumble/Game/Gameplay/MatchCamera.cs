// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Game/Gameplay/MatchCamera.cs at ff49202 (MIT).
// Ported from Godot NetRumble gameplay_screen.gd.
#nullable enable

using System;
using NetRumble.Game.Fx;
using NetRumble.Game.Rendering;
using UnityEngine;
using CoreVector2 = System.Numerics.Vector2;

namespace NetRumble.Game.Gameplay
{
    /// <summary>
    /// Follows the local ship and keeps the view inside the world. Replaces the
    /// <c>Camera2D</c> that Godot's <c>gameplay_screen.gd</c> makes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Godot's order.</b> Camera2D smooths toward the ship itself, then clamps the view
    /// rectangle that it shows to the world. MonoGame clamped the target first, and clamped
    /// with the design size, not with the size on screen. This camera follows Godot: the
    /// smoothed point follows the ship past the edge, so the view leaves the edge at once
    /// when the ship turns back.
    /// </para>
    /// <para>
    /// The smoothing is Godot's plain lerp with a weight of <c>speed * delta</c>, not the
    /// frame-rate-independent form. The weight stops at 1, so a long frame cannot overshoot.
    /// A view wider than the world centres on it.
    /// </para>
    /// </remarks>
    internal sealed class MatchCamera : IDisposable
    {
        private const float SmoothingSpeed = 8.0f;

        private const float CameraDistance = 10.0f;

        private readonly Camera _camera;
        private readonly Transform _parent;
        private CoreVector2 _smoothed;

        public MatchCamera(Transform parent)
        {
            _parent = parent;
            var host = new GameObject("Match Camera");
            host.transform.SetParent(parent, false);

            _camera = host.AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Starfield.BackgroundColor;
            _camera.nearClipPlane = 0.1f;
            _camera.farClipPlane = CameraDistance * 2.0f;

            // Above any camera that the scene has, so the match is what the player sees.
            _camera.depth = 100.0f;
            UpdateViewSize();
        }

        /// <summary>The centre of the view, in core space.</summary>
        public CoreVector2 Position { get; private set; }

        /// <summary>Half the width of the view, in world units.</summary>
        public float HalfWidth { get; private set; }

        /// <summary>Half the height of the view, in world units.</summary>
        public float HalfHeight { get; private set; }

        /// <summary>The part of the world that the view shows.</summary>
        public ViewArea View => new ViewArea(Position, HalfWidth, HalfHeight);

        /// <summary>
        /// Fits the view to the window: at least the design size on both axes, and more on
        /// the axis where the window is longer.
        /// </summary>
        public void UpdateViewSize()
        {
            var aspect = Math.Max(_camera.aspect, 0.01f);
            HalfHeight = Math.Max(DesignView.Height * 0.5f, DesignView.Width * 0.5f / aspect);
            HalfWidth = HalfHeight * aspect;
            _camera.orthographicSize = HalfHeight;
        }

        /// <summary>Jumps to <paramref name="target"/>, as Godot's <c>reset_smoothing</c> does.</summary>
        public void SnapTo(CoreVector2 target, int worldWidth, int worldHeight)
        {
            _smoothed = target;
            Apply(worldWidth, worldHeight);
        }

        /// <summary>Moves the smoothed point toward <paramref name="target"/>, then clamps the view.</summary>
        /// <param name="target">The point to follow, or null to hold the camera where it is.</param>
        public void Update(CoreVector2? target, int worldWidth, int worldHeight, float delta)
        {
            if (target is { } point)
            {
                var weight = Math.Clamp(SmoothingSpeed * delta, 0.0f, 1.0f);
                _smoothed += (point - _smoothed) * weight;
            }

            Apply(worldWidth, worldHeight);
        }

        /// <summary>The world point under a screen pixel, in core space.</summary>
        public CoreVector2 ScreenToCore(Vector2 screenPixel)
            => CoreSpace.ToCore(_camera.ScreenToWorldPoint(new Vector3(screenPixel.x, screenPixel.y, CameraDistance)));

        public Vector3 WorldToViewportPoint(CoreVector2 position)
            => _camera.WorldToViewportPoint(_parent.TransformPoint(CoreSpace.ToUnity(position)));

        public void Dispose()
        {
            if (_camera != null)
            {
                UnityEngine.Object.Destroy(_camera.gameObject);
            }
        }

        private void Apply(int worldWidth, int worldHeight)
        {
            Position = new CoreVector2(
                ClampAxis(_smoothed.X, HalfWidth, worldWidth),
                ClampAxis(_smoothed.Y, HalfHeight, worldHeight));

            _camera.transform.localPosition = CoreSpace.ToUnity(Position, -CameraDistance);
        }

        private static float ClampAxis(float value, float half, int worldSize)
            => worldSize <= half * 2.0f ? worldSize * 0.5f : Math.Clamp(value, half, worldSize - half);
    }
}

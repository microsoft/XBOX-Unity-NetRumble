// Ported from XBOX-Godot-NetRumble scripts/ui/screens/gameplay_screen.gd at 6db9e8e (MIT).
#nullable enable

using System;
using NetRumble.Core;
using NetRumble.Game.Content;
using NetRumble.Game.Rendering;
using UnityEngine;
using CoreVector2 = System.Numerics.Vector2;

namespace NetRumble.Game.Fx
{
    /// <summary>
    /// A full-view additive flash for a destroyed ship or a blast near the local ship.
    /// MonoGame NetRumble has no flash.
    /// </summary>
    /// <remarks>
    /// The flash is additive, so it brightens the view and does not hide the explosion. Its
    /// strength falls with the distance from the local ship, so a blast across the field is a
    /// dim pulse and a blast close by fills the view. A new flash takes the brighter of the
    /// two strengths, so a chain of kills cannot stack into solid white.
    /// </remarks>
    internal sealed class ScreenFlash : IDisposable
    {
        private const float NearDistance = 900.0f;
        private const float DestructionStrength = 0.62f;
        private const float DetonationStrength = 0.22f;

        /// <summary>A weaker flash is not shown.</summary>
        private const float MinimumStrength = 0.01f;

        private const float FadeSeconds = 0.35f;

        private static readonly Color DestructionColor = new Color(1.0f, 0.86f, 0.62f);
        private static readonly Color DetonationColor = new Color(1.0f, 0.7f, 0.35f);

        private readonly QuadMesh _quad;
        private Color _color;
        private float _peak;
        private float _elapsed = FadeSeconds;

        public ScreenFlash(GameContent content, Transform parent)
        {
            _quad = new QuadMesh(
                "Screen Flash",
                parent,
                new QuadLayer(content.QuadMaterial(Texture2D.whiteTexture, QuadBlend.Additive), DrawOrder.ScreenFlash),
                1);
        }

        /// <summary>The alpha of the flash now.</summary>
        private float Alpha => _elapsed >= FadeSeconds ? 0.0f : _peak * (1.0f - ExpoOut(_elapsed / FadeSeconds));

        /// <summary>Starts a flash for the events that flash, as in Godot.</summary>
        /// <param name="localShipPosition">The local ship, or null when there is none.</param>
        public void OnGameplayEvent(GameplayEventType eventType, CoreVector2 position, CoreVector2? localShipPosition)
        {
            Color color;
            float strength;

            switch (eventType)
            {
                case GameplayEventType.ShipDestroyed:
                    color = DestructionColor;
                    strength = DestructionStrength;
                    break;
                case GameplayEventType.MineDetonated:
                case GameplayEventType.RocketDetonated:
                    color = DetonationColor;
                    strength = DetonationStrength;
                    break;
                default:
                    return;
            }

            if (localShipPosition is { } ship)
            {
                var distance = CoreVector2.Distance(ship, position);
                strength *= 1.0f - Mathf.Clamp01(distance / NearDistance);
            }

            if (strength <= MinimumStrength)
            {
                return;
            }

            _peak = Math.Max(strength, Alpha);
            _color = color;
            _elapsed = 0.0f;
        }

        /// <summary>Fades the flash and stretches it over the view.</summary>
        public void Update(float delta, ViewArea view)
        {
            _elapsed = Math.Min(_elapsed + delta, FadeSeconds);
            _quad.Clear();

            var alpha = Alpha;

            if (alpha > 0.0f)
            {
                _quad.AddRect(view.ToUnityRect(), new Color(_color.r, _color.g, _color.b, alpha));
            }

            _quad.Upload();
        }

        public void Dispose() => _quad.Dispose();

        /// <summary>Godot's <c>TRANS_EXPO</c> with <c>EASE_OUT</c>, the easing of its flash fade.</summary>
        private static float ExpoOut(float t) => t >= 1.0f ? 1.0f : 1.0f - MathF.Pow(2.0f, -10.0f * t);
    }
}

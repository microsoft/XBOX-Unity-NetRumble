// The passing lights of a match: shots, power-ups and explosions, at most 32 in a frame, for the lit body shader.
// Ported from Godot NetRumble projectile.gd, power_up.gd and explosion_light.gd.
#nullable enable

using System;
using NetRumble.Core;
using NetRumble.Game.Fx;
using NetRumble.Game.Rendering;
using UnityEngine;
using CoreVector2 = System.Numerics.Vector2;

namespace NetRumble.Game.Gameplay
{
    /// <summary>
    /// The passing lights of a match, which the lit body shader adds to the bodies near them: the shots, the power-ups
    /// and the explosions.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Godot hangs a <c>PointLight2D</c> on each shot that has a light, on each power-up and on two kinds of explosion.
    /// Each frame, the field collects the same lights and gives them to the shader as global values: the position and
    /// the reach of each light, and its colour times its brightness. A shot's light has the colour of the shot, and a
    /// power-up's light the colour of the power-up. An explosion's light is white.
    /// </para>
    /// <para>
    /// <b>At most 32 lights.</b> When more lights shine, the field keeps the 32
    /// nearest the centre of the view. Godot has no limit. The field counts the most
    /// lights that wanted to shine in one frame, and the frames that had more than 32.
    /// </para>
    /// <para>
    /// <b>No allocation.</b> The lists have fixed sizes, and the field fills them in place each frame.
    /// </para>
    /// </remarks>
    internal sealed class LightField : IDisposable
    {
        /// <summary>The most lights in a frame. The lit body shader's list has the same size.</summary>
        public const int MaxLights = 32;

        /// <summary>The most explosion lights at once. A new one takes the place of the oldest.</summary>
        private const int MaxExplosions = 16;

        /// <summary>The brightness of a power-up's light.</summary>
        private const float PowerUpLightEnergy = 0.9f;

        private static readonly int LightsId = Shader.PropertyToID("_NetRumbleLights");
        private static readonly int LightColorsId = Shader.PropertyToID("_NetRumbleLightColors");
        private static readonly int LightCountId = Shader.PropertyToID("_NetRumbleLightCount");

        private readonly Vector4[] _lights = new Vector4[MaxLights];
        private readonly Vector4[] _colors = new Vector4[MaxLights];
        private readonly float[] _distances = new float[MaxLights];
        private readonly RunningExplosion[] _explosions = new RunningExplosion[MaxExplosions];
        private CoreVector2 _viewCentre;
        private int _count;
        private int _wanted;
        private int _farthest;
        private int _peak;
        private int _cappedFrames;

        /// <summary>Starts the light of an event's effect, when the effect has one.</summary>
        public void OnGameplayEvent(GameplayEventType eventType, CoreVector2 position)
        {
            var light = EffectLibrary.LightFor(eventType);

            if (light is null)
            {
                return;
            }

            var slot = 0;

            for (var i = 0; i < _explosions.Length; i++)
            {
                if (_explosions[i].Light is null)
                {
                    slot = i;
                    break;
                }

                if (_explosions[i].Elapsed > _explosions[slot].Elapsed)
                {
                    slot = i;
                }
            }

            _explosions[slot] = new RunningExplosion { Light = light, Position = position, Elapsed = 0.0f };
        }

        /// <summary>Moves each explosion light on by one frame, and ends the ones whose fall is over.</summary>
        public void Update(float frameSeconds)
        {
            for (var i = 0; i < _explosions.Length; i++)
            {
                if (_explosions[i].Light is not { } light)
                {
                    continue;
                }

                _explosions[i].Elapsed += frameSeconds;

                if (_explosions[i].Elapsed >= light.Lifetime)
                {
                    _explosions[i] = default;
                }
            }
        }

        /// <summary>
        /// Collects this frame's lights, keeps the 32 nearest <paramref name="viewCentre"/>, and gives them to the lit
        /// body shader.
        /// </summary>
        public void Publish(World world, CoreVector2 viewCentre)
        {
            _viewCentre = viewCentre;
            _count = 0;
            _wanted = 0;

            foreach (var projectile in world.ActiveProjectileValues)
            {
                var spec = projectile.Spec;

                if (projectile.IsActive && spec.LightRadius > 0.0f && spec.LightEnergy > 0.0f)
                {
                    Offer(
                        projectile.Position,
                        spec.LightRadius,
                        MatchRenderer.ShotTint(world, projectile),
                        spec.LightEnergy);
                }
            }

            foreach (var powerUp in world.ActivePowerUpValues)
            {
                if (powerUp.IsActive)
                {
                    var definition = powerUp.Definition;
                    Offer(
                        powerUp.Position,
                        definition.LightRadius,
                        CoreSpace.ToColor(definition.Tint),
                        PowerUpLightEnergy);
                }
            }

            for (var i = 0; i < _explosions.Length; i++)
            {
                if (_explosions[i].Light is { } light)
                {
                    var elapsed = _explosions[i].Elapsed;
                    Offer(_explosions[i].Position, light.RadiusAt(elapsed), Color.white, light.EnergyAt(elapsed));
                }
            }

            _peak = Math.Max(_peak, _wanted);

            if (_wanted > MaxLights)
            {
                _cappedFrames++;
            }

            Shader.SetGlobalVectorArray(LightsId, _lights);
            Shader.SetGlobalVectorArray(LightColorsId, _colors);
            Shader.SetGlobalFloat(LightCountId, _count);
        }

        /// <summary>
        /// Reports the most lights that wanted to shine in one frame and the frames that had too many,
        /// then counts again from zero. <paramref name="litBodies"/> says whether the bodies took these lights.
        /// </summary>
        public void ReportCounts(IRenderEvidence evidence, bool litBodies)
        {
            if (evidence is null)
            {
                throw new ArgumentNullException(nameof(evidence));
            }

            evidence.LightsCounted(_peak, _cappedFrames, litBodies);
            _peak = 0;
            _cappedFrames = 0;
        }

        /// <summary>Turns every light off, so that no light outlives its match.</summary>
        public void Dispose()
        {
            Array.Clear(_explosions, 0, _explosions.Length);
            _count = 0;
            Shader.SetGlobalFloat(LightCountId, 0.0f);
        }

        private void Offer(CoreVector2 position, float radius, Color color, float energy)
        {
            if (radius <= 0.0f || energy <= 0.0f)
            {
                return;
            }

            _wanted++;
            var distance = CoreVector2.DistanceSquared(position, _viewCentre);
            int index;

            if (_count < MaxLights)
            {
                index = _count;
                _count++;
            }
            else if (distance < _distances[_farthest])
            {
                index = _farthest;
            }
            else
            {
                return;
            }

            var place = CoreSpace.ToUnity(position);
            _lights[index] = new Vector4(place.x, place.y, radius, 0.0f);

            // Godot puts a light's brightness into the alpha of its colour, and its light pass multiplies by both.
            var strength = energy * color.a;
            _colors[index] = new Vector4(color.r * strength, color.g * strength, color.b * strength, 0.0f);
            _distances[index] = distance;

            if (_count == MaxLights)
            {
                FindFarthest();
            }
        }

        private void FindFarthest()
        {
            _farthest = 0;

            for (var i = 1; i < MaxLights; i++)
            {
                if (_distances[i] > _distances[_farthest])
                {
                    _farthest = i;
                }
            }
        }

        /// <summary>One explosion light that runs: its curve, where it is, and how long it has run.</summary>
        private struct RunningExplosion
        {
            public ExplosionLight? Light;
            public CoreVector2 Position;
            public float Elapsed;
        }
    }
}

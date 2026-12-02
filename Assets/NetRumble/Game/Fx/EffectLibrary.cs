// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Game/Fx/EffectLibrary.cs at ff49202 (MIT).
// Ported from Godot NetRumble particle_manager.gd, gameplay_events.tres and nine scenes.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core;
using UnityEngine;
using CoreVector2 = System.Numerics.Vector2;

namespace NetRumble.Game.Fx
{
    /// <summary>
    /// The event-to-effect and event-to-sound tables, from Godot's
    /// <c>assets/fx/gameplay_events.tres</c> and <c>scripts/fx/particle_manager.gd</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Godot changed three rows after MonoGame's port. A destroyed ship plays
    /// <c>ship_destruction.tscn</c>, which has five emitters, not <c>ship_explosion.tscn</c>.
    /// Buff and restore pickups play <c>pickup_burst.tscn</c> and the PowerUpTouch sound. The
    /// game core raises those two events, so these rows follow Godot. No Godot event plays
    /// <c>ship_explosion.tscn</c>, so it is not here.
    /// </para>
    /// <para>
    /// The two tables have different shapes, as in MonoGame. LaserFired and RocketFired play
    /// a sound only, LaserImpact plays particles only, and ShipDestroyed plays two sounds.
    /// RocketTrail plays nothing: <see cref="RocketTrails"/> draws the rocket smoke. No code
    /// raises ShipSpawned, in Godot or in MonoGame, so its two rows never play. They stay
    /// for parity.
    /// </para>
    /// <para>
    /// Godot also hangs a <c>PointLight2D</c> on the ship destruction and on the pickup burst. Their curves are here,
    /// as <see cref="ShipDestructionLight"/> and <see cref="PickupBurstLight"/>, and the match's light field runs them.
    /// </para>
    /// </remarks>
    public static class EffectLibrary
    {
        public static readonly ParticleBurstDefinition LaserImpact = new ParticleBurstDefinition(
            "LaserImpact",
            new ParticleEmitterDefinition
            {
                TextureKey = "Particle_Spark",
                Layer = ParticleLayer.Glow,
                Amount = 10,
                Lifetime = 0.35f,
                VelocityMin = 52.0f,
                VelocityMax = 130.0f,
                DampingMin = 104.0f,
                DampingMax = 104.0f,
                ScaleMin = 0.25f,
                ScaleMax = 0.75f,
            });

        public static readonly ParticleBurstDefinition ShipSpawn = new ParticleBurstDefinition(
            "ShipSpawn",
            new ParticleEmitterDefinition
            {
                TextureKey = "Particle_Default",
                Layer = ParticleLayer.Glow,
                Amount = 24,
                Lifetime = 0.8f,
                VelocityMin = 36.0f,
                VelocityMax = 90.0f,
                DampingMin = 72.0f,
                DampingMax = 72.0f,
                ScaleMin = 0.25f,
                ScaleMax = 0.75f,
            });

        /// <summary>
        /// Sparks, a fireball, a shockwave ring, tumbling debris and smoke. The debris and the
        /// smoke have no <c>CanvasItemMaterial</c>, so they blend normally over the glow.
        /// </summary>
        public static readonly ParticleBurstDefinition ShipDestruction = new ParticleBurstDefinition(
            "ShipDestruction",
            new ParticleEmitterDefinition
            {
                TextureKey = "Particle_Spark",
                Layer = ParticleLayer.Glow,
                Amount = 140,
                Lifetime = 1.4f,
                VelocityMin = 140.0f,
                VelocityMax = 620.0f,
                DampingMin = 220.0f,
                DampingMax = 420.0f,
                ScaleMin = 0.35f,
                ScaleMax = 1.4f,
                Color = new Color(1.0f, 0.85f, 0.35f, 1.0f),
                ColorRamp = ColorRamp.Fireball,
            },
            new ParticleEmitterDefinition
            {
                TextureKey = "Particle_Default",
                Layer = ParticleLayer.Glow,
                Amount = 36,
                Lifetime = 0.85f,
                EmissionRadius = 26.0f,
                VelocityMin = 10.0f,
                VelocityMax = 130.0f,
                DampingMin = 180.0f,
                DampingMax = 180.0f,
                ScaleMin = 3.0f,
                ScaleMax = 7.5f,
                Color = new Color(1.0f, 0.95f, 0.75f, 1.0f),
                ColorRamp = ColorRamp.Fireball,
            },
            new ParticleEmitterDefinition
            {
                TextureKey = "Particle_Default",
                Layer = ParticleLayer.Glow,
                Amount = 64,
                Lifetime = 0.7f,
                EmissionRadius = 8.0f,
                VelocityMin = 900.0f,
                VelocityMax = 980.0f,
                DampingMin = 900.0f,
                DampingMax = 900.0f,
                ScaleMin = 1.2f,
                ScaleMax = 2.2f,
                ScaleCurve = ScaleCurve.Shockwave,
            },
            new ParticleEmitterDefinition
            {
                TextureKey = "Particle_Spark",
                Layer = ParticleLayer.Debris,
                Amount = 40,
                Lifetime = 2.2f,
                VelocityMin = 60.0f,
                VelocityMax = 260.0f,
                DampingMin = 40.0f,
                DampingMax = 90.0f,
                AngularVelocityMin = -220.0f,
                AngularVelocityMax = 220.0f,
                ScaleMin = 0.2f,
                ScaleMax = 0.6f,
                Color = new Color(0.9f, 0.75f, 0.55f, 1.0f),
            },
            new ParticleEmitterDefinition
            {
                TextureKey = "Particle_Smoke",
                Layer = ParticleLayer.Smoke,
                Amount = 44,
                Lifetime = 2.4f,
                EmissionRadius = 20.0f,
                VelocityMin = 20.0f,
                VelocityMax = 140.0f,
                DampingMin = 70.0f,
                DampingMax = 70.0f,
                ScaleMin = 1.0f,
                ScaleMax = 3.0f,
                Color = new Color(0.35f, 0.32f, 0.32f, 1.0f),
            })
            {
                UsesLocalPlayerTint = false,
            };

        public static readonly ParticleBurstDefinition MineDetonation = new ParticleBurstDefinition(
            "MineDetonation",
            new ParticleEmitterDefinition
            {
                TextureKey = "Particle_Spark",
                Layer = ParticleLayer.Glow,
                Amount = 40,
                Lifetime = 1.0f,
                VelocityMin = 104.0f,
                VelocityMax = 260.0f,
                DampingMin = 208.0f,
                DampingMax = 208.0f,
                ScaleMin = 0.25f,
                ScaleMax = 0.75f,
                Color = new Color(1.0f, 0.270588f, 0.0f, 1.0f),
            })
            {
                UsesLocalPlayerTint = false,
            };

        public static readonly ParticleBurstDefinition RocketDetonation = new ParticleBurstDefinition(
            "RocketDetonation",
            new ParticleEmitterDefinition
            {
                TextureKey = "Particle_Spark",
                Layer = ParticleLayer.Glow,
                Amount = 32,
                Lifetime = 0.8f,
                VelocityMin = 84.0f,
                VelocityMax = 210.0f,
                DampingMin = 168.0f,
                DampingMax = 168.0f,
                ScaleMin = 0.25f,
                ScaleMax = 0.75f,
                Color = new Color(1.0f, 0.647059f, 0.0f, 1.0f),
            })
            {
                UsesLocalPlayerTint = false,
            };

        public static readonly ParticleBurstDefinition PowerUpBurst = new ParticleBurstDefinition(
            "PowerUpBurst",
            new ParticleEmitterDefinition
            {
                TextureKey = "Particle_Default",
                Layer = ParticleLayer.Glow,
                Amount = 20,
                Lifetime = 0.6f,
                VelocityMin = 40.0f,
                VelocityMax = 100.0f,
                DampingMin = 80.0f,
                DampingMax = 80.0f,
                ScaleMin = 0.25f,
                ScaleMax = 0.75f,
                Color = new Color(1.0f, 1.0f, 0.0f, 1.0f),
            });

        public static readonly ParticleBurstDefinition PickupBurst = new ParticleBurstDefinition(
            "PickupBurst",
            new ParticleEmitterDefinition
            {
                TextureKey = "Particle_Default",
                Layer = ParticleLayer.Glow,
                Amount = 34,
                Lifetime = 0.7f,
                VelocityMin = 90.0f,
                VelocityMax = 260.0f,
                DampingMin = 200.0f,
                DampingMax = 200.0f,
                ScaleMin = 0.4f,
                ScaleMax = 1.2f,
            });

        public static readonly ParticleBurstDefinition AsteroidImpact = new ParticleBurstDefinition(
            "AsteroidImpact",
            new ParticleEmitterDefinition
            {
                TextureKey = "Particle_Spark",
                Layer = ParticleLayer.Glow,
                Amount = 8,
                Lifetime = 0.3f,
                VelocityMin = 36.0f,
                VelocityMax = 90.0f,
                DampingMin = 72.0f,
                DampingMax = 72.0f,
                ScaleMin = 0.25f,
                ScaleMax = 0.75f,
                Color = new Color(0.827451f, 0.827451f, 0.827451f, 1.0f),
            });

        /// <summary>
        /// The smoke behind a live rocket. Godot emits <c>amount</c> particles over each
        /// <c>lifetime</c>: 27 in 0.45 s, one each 1/60 s. So <see cref="RocketTrails"/>
        /// emits one particle for each rocket at each simulation step.
        /// </summary>
        public static readonly ParticleEmitterDefinition RocketTrail = new ParticleEmitterDefinition
        {
            TextureKey = "Particle_Smoke",
            Layer = ParticleLayer.Trail,
            Amount = 27,
            Lifetime = 0.45f,
            Direction = new CoreVector2(0.0f, 1.0f),
            SpreadDegrees = 25.0f,
            VelocityMin = 4.8f,
            VelocityMax = 12.0f,
            DampingMin = 9.6f,
            DampingMax = 9.6f,
            ScaleMin = 0.25f,
            ScaleMax = 0.75f,
            Color = new Color(0.827451f, 0.827451f, 0.827451f, 1.0f),
        };

        /// <summary>
        /// The light of a ship destruction, from Godot's <c>ship_destruction.tscn</c>. Godot's light is white.
        /// </summary>
        public static readonly ExplosionLight ShipDestructionLight = new ExplosionLight
        {
            PeakEnergy = 7.0f,
            Attack = 0.05f,
            Decay = 1.1f,
            Radius = 460.0f,
            Expansion = 0.7f,
        };

        /// <summary>
        /// The light of a pickup burst, from Godot's <c>pickup_burst.tscn</c>. Godot's light is white.
        /// </summary>
        public static readonly ExplosionLight PickupBurstLight = new ExplosionLight
        {
            PeakEnergy = 2.5f,
            Attack = 0.04f,
            Decay = 0.5f,
            Radius = 220.0f,
            Expansion = 0.5f,
        };

        /// <summary>One slot for each <see cref="GameplayEventType"/> value.</summary>
        internal static readonly int EventTypeCount = CountEventTypes();

        private static readonly ParticleBurstDefinition?[] EffectsByEvent = BuildEffects();

        private static readonly string[][] SoundsByEvent = BuildSounds();

        private static readonly ExplosionLight?[] LightsByEvent = BuildLights();

        private static readonly ParticleEmitterDefinition[] Emitters = CollectEmitters();

        /// <summary>The effect an event plays, or null when it plays none.</summary>
        internal static ParticleBurstDefinition? EffectFor(GameplayEventType eventType)
        {
            var index = (int)eventType;
            return index >= 0 && index < EffectsByEvent.Length ? EffectsByEvent[index] : null;
        }

        /// <summary>The light of an event's effect, or null when its effect has none.</summary>
        internal static ExplosionLight? LightFor(GameplayEventType eventType)
        {
            var index = (int)eventType;
            return index >= 0 && index < LightsByEvent.Length ? LightsByEvent[index] : null;
        }

        /// <summary>The <see cref="Content.GameContent"/> sound keys an event plays, in order.</summary>
        internal static IReadOnlyList<string> SoundKeysFor(GameplayEventType eventType)
        {
            var index = (int)eventType;
            return index >= 0 && index < SoundsByEvent.Length ? SoundsByEvent[index] : Array.Empty<string>();
        }

        internal static bool HasPresentation(GameplayEventType eventType)
            => EffectFor(eventType) is not null || LightFor(eventType) is not null || SoundKeysFor(eventType).Count > 0;

        /// <summary>Every emitter that can play, the rocket smoke included.</summary>
        internal static IReadOnlyList<ParticleEmitterDefinition> AllEmitters => Emitters;

        private static int CountEventTypes()
        {
            var highest = 0;

            foreach (GameplayEventType value in Enum.GetValues(typeof(GameplayEventType)))
            {
                highest = Math.Max(highest, (int)value);
            }

            return highest + 1;
        }

        private static ParticleBurstDefinition?[] BuildEffects()
        {
            var effects = new ParticleBurstDefinition?[EventTypeCount];
            effects[(int)GameplayEventType.LaserImpact] = LaserImpact;
            effects[(int)GameplayEventType.ShipSpawned] = ShipSpawn;
            effects[(int)GameplayEventType.ShipDestroyed] = ShipDestruction;
            effects[(int)GameplayEventType.MineDetonated] = MineDetonation;
            effects[(int)GameplayEventType.RocketDetonated] = RocketDetonation;
            effects[(int)GameplayEventType.PowerUpSpawned] = PowerUpBurst;
            effects[(int)GameplayEventType.PowerUpCollected] = PowerUpBurst;
            effects[(int)GameplayEventType.AsteroidImpact] = AsteroidImpact;
            effects[(int)GameplayEventType.BuffCollected] = PickupBurst;
            effects[(int)GameplayEventType.RestoreCollected] = PickupBurst;
            return effects;
        }

        private static string[][] BuildSounds()
        {
            var sounds = new string[EventTypeCount][];

            for (var i = 0; i < sounds.Length; i++)
            {
                sounds[i] = Array.Empty<string>();
            }

            sounds[(int)GameplayEventType.LaserFired] = new[] { "LaserFire" };
            sounds[(int)GameplayEventType.ShipSpawned] = new[] { "PlayerSpawn" };

            // The shockwave is the low thump under the crack of the explosion; Godot layers
            // the two clips.
            sounds[(int)GameplayEventType.ShipDestroyed] = new[] { "ExplosionShockwave", "ExplosionLarge" };
            sounds[(int)GameplayEventType.MineDetonated] = new[] { "ExplosionLarge" };
            sounds[(int)GameplayEventType.RocketFired] = new[] { "RocketFire" };
            sounds[(int)GameplayEventType.RocketDetonated] = new[] { "ExplosionMedium" };
            sounds[(int)GameplayEventType.PowerUpSpawned] = new[] { "PowerUpSpawn" };
            sounds[(int)GameplayEventType.PowerUpCollected] = new[] { "PowerUpTouch" };
            sounds[(int)GameplayEventType.BuffCollected] = new[] { "PowerUpTouch" };
            sounds[(int)GameplayEventType.RestoreCollected] = new[] { "PowerUpTouch" };
            sounds[(int)GameplayEventType.AsteroidImpact] = new[] { "AsteroidTouch" };
            return sounds;
        }

        /// <summary>The two effects that carry a light in Godot: the ship destruction and the pickup burst.</summary>
        private static ExplosionLight?[] BuildLights()
        {
            var lights = new ExplosionLight?[EventTypeCount];
            lights[(int)GameplayEventType.ShipDestroyed] = ShipDestructionLight;
            lights[(int)GameplayEventType.BuffCollected] = PickupBurstLight;
            lights[(int)GameplayEventType.RestoreCollected] = PickupBurstLight;
            return lights;
        }

        private static ParticleEmitterDefinition[] CollectEmitters()
        {
            var emitters = new List<ParticleEmitterDefinition> { RocketTrail };

            foreach (var burst in EffectsByEvent)
            {
                if (burst is null)
                {
                    continue;
                }

                for (var i = 0; i < burst.Emitters.Count; i++)
                {
                    if (!emitters.Contains(burst.Emitters[i]))
                    {
                        emitters.Add(burst.Emitters[i]);
                    }
                }
            }

            return emitters.ToArray();
        }
    }
}

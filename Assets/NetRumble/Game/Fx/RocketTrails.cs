// Ported from XBOX-Godot-NetRumble scenes/gameplay/entities/rocket.tscn
// and scripts/gameplay/objects/rocket_projectile.gd at 6db9e8e (MIT).
#nullable enable

using NetRumble.Core;
using NetRumble.Core.Objects;

namespace NetRumble.Game.Fx
{
    /// <summary>
    /// The smoke behind each live rocket. MonoGame NetRumble has no rocket smoke.
    /// </summary>
    /// <remarks>
    /// Godot gives each rocket a <c>CPUParticles2D</c> that emits while the rocket is active.
    /// The smoke has no tint, and its particles stay in world space, so they hang where the
    /// rocket was.
    /// </remarks>
    internal static class RocketTrails
    {
        /// <summary>Emits one smoke particle for each live rocket. Call it after each simulation step.</summary>
        public static void EmitStep(World world, CpuParticles particles)
        {
            foreach (var projectile in world.ActiveProjectileValues)
            {
                if (projectile is RocketProjectile rocket && rocket.IsTrailEmitting)
                {
                    particles.EmitOne(EffectLibrary.RocketTrail, rocket.Position, rocket.Rotation);
                }
            }
        }
    }
}

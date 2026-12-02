// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Tuning/TuningLibrary.cs at ff49202 (MIT).
// Ported from Godot NetRumble assets/tuning/*.tres, projectile_tuning.gd, assets.gd,
// matchmaking_flow.gd and matchmaking_service.gd.
#nullable enable

using System;
using System.Collections.Generic;

namespace NetRumble.Core.Tuning
{
    /// <summary>
    /// The shipped tuning values, replacing the <c>.tres</c> resources under
    /// <c>assets/tuning/</c> in XBOX Godot NetRumble.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each instance sets every value of its source resource. A value that the resource
    /// leaves out is the script default that Godot falls back to. This keeps one Unity line
    /// for each value of the Godot resources.
    /// </para>
    /// <para>
    /// The instances are immutable, so these static properties are read-only caches and
    /// no code can retune a running match.
    /// </para>
    /// </remarks>
    public static class TuningLibrary
    {
        public static ShipTuning Ship { get; } = new ShipTuning
        {
            SpeedMax = 400.0f,
            VelocityMax = 400.0f,
            VelocityDecayRate = 0.7f,
            RotationPerSecond = 6.0f,
            AngleThreshold = 0.001f,
            ThrusterVelocityThresholdSquared = 100.0f,
            HealthMax = 25.0f,
            ShieldMax = 100.0f,
            ShieldRechargeRate = 50.0f,
            ShieldRechargeDelay = 2.5f,
            InvulnerableTimerMax = 4.0f,
            Mass = 32.0f,
            Radius = 24.0f,
            RadiusNoShield = 20.0f,
            WeaponFireRate = 0.15f,
            FireRateTripleLaser = 0.3f,
            FireRateRocket = 0.5f,
            FireThresholdSquared = 0.25f,
            MineDeployRate = 3.0f,
            ShieldAlphaMax = 0.588f,
            TextureDimension = 64.0f,
            ShieldTextureDimension = 162.0f,
            ThrusterTextureDimension = 180.0f,
        };

        public static AsteroidTuning Asteroid { get; } = new AsteroidTuning
        {
            VelocityInitialMin = 32.0f,
            VelocityInitialMax = 96.0f,
            VelocityMinThreshold = 25.0f,
            VelocityDecayRate = 0.15f,
            VelocityMassRatioToRotationScalar = 0.0017f,
            RadiusTiny = 14.0f,
            RadiusSmall = 24.0f,
            RadiusMedium = 40.0f,
            RadiusLarge = 64.0f,
            RadiusHuge = 96.0f,
            RadiusHealthRatio = 1.5f,
            RadiusMassRatio = 0.5f,
            SplitCount = 2,
            SplitSpeedMin = 60.0f,
            SplitSpeedMax = 140.0f,
            SplitSpawnSpread = 1.15f,
            SplitAngleJitter = 0.5f,
            MomentumDamageScalar = 0.007f,
            TextureRadius = 117.0f,
            Textures = Array.AsReadOnly(new[] { "Asteroid0", "Asteroid1", "Asteroid2" }),
        };

        public static PlayerPalette Palette { get; } = new PlayerPalette
        {
            Colors = Array.AsReadOnly(new[]
            {
                new RgbaColor(255, 0, 0),
                new RgbaColor(255, 165, 0),
                new RgbaColor(255, 255, 0),
                new RgbaColor(173, 255, 47),
                new RgbaColor(0, 200, 80),
                new RgbaColor(40, 150, 255),
                new RgbaColor(160, 110, 255),
                new RgbaColor(255, 80, 220),
            }),
            Names = Array.AsReadOnly(new[]
            {
                "Red",
                "Orange",
                "Yellow",
                "Green Yellow",
                "Green",
                "Blue",
                "Blue Violet",
                "Magenta",
            }),
        };

        public static ProjectileTuning Laser { get; } = new ProjectileTuning
        {
            ProjectileType = ProjectileType.Laser,
            Mass = 0.5f,
            Radius = 4.0f,
            Velocity = 640.0f,
            Health = 1.0f,
            Duration = 5.0f,
            DamageAmount = 20.0f,
            DamageRadius = 0.0f,
            CanDamageOwner = false,
            DragPerSecond = 0.0f,
            MinimumVelocitySquared = 0.0f,
            RotationSpeed = 0.0f,
            Texture = "Projectile_Laser",
            SpriteRotation = 0.0f,
        };

        public static ProjectileTuning Mine { get; } = new ProjectileTuning
        {
            ProjectileType = ProjectileType.Mine,
            Mass = 5.0f,
            Radius = 10.0f,
            Velocity = 80.0f,
            Health = 150.0f,
            Duration = 20.0f,
            DamageAmount = 200.0f,
            DamageRadius = 300.0f,
            CanDamageOwner = false,
            DragPerSecond = 0.9f,
            MinimumVelocitySquared = 100.0f,
            RotationSpeed = 1.0f,
            Texture = "Projectile_Mine",
            SpriteRotation = 0.0f,
        };

        public static ProjectileTuning Rocket { get; } = new ProjectileTuning
        {
            ProjectileType = ProjectileType.Rocket,
            Mass = 10.0f,
            Radius = 8.0f,
            Velocity = 650.0f,
            Health = 1.0f,
            Duration = 4.0f,
            DamageAmount = 150.0f,
            DamageRadius = 128.0f,
            CanDamageOwner = false,
            DragPerSecond = 0.0f,
            MinimumVelocitySquared = 0.0f,
            RotationSpeed = 0.0f,
            Texture = "Projectile_Rocket",
            SpriteRotation = 0.0f,
        };

        /// <summary>
        /// The match rules. Deathmatch - free-for-all, four players, first to five kills -
        /// is the only mode the game has.
        /// </summary>
        public static GameModeConfig Deathmatch { get; } = new GameModeConfig
        {
            ModeType = GameModeType.Deathmatch,
            DisplayName = "Deathmatch",
            PlayerCount = 4,
            TargetScore = 5,
            TimeLimit = 600.0f,
        };

        /// <summary>
        /// The sizes and the time budgets of Quick Match. Godot keeps them as constants of its group
        /// flow and of its matchmaking service. A pass of a restart of the multiplayer services has
        /// 15 s, where Godot has no limit, and a pass past it counts as failed.
        /// </summary>
        public static MatchmakingTuning Matchmaking { get; } = new MatchmakingTuning
        {
            Capacity = 4,
            MinMatchSize = 2,
            Entry = TimeSpan.FromSeconds(45.0),
            Freeze = TimeSpan.FromSeconds(15.0),
            Restore = TimeSpan.FromSeconds(15.0),
            StateRequest = TimeSpan.FromSeconds(15.0),
            CancelGrace = TimeSpan.FromSeconds(5.0),
            ArrangedJoin = TimeSpan.FromSeconds(30.0),
            Handoff = TimeSpan.FromSeconds(90.0),
            OwnerNetwork = TimeSpan.FromSeconds(30.0),
            Commit = TimeSpan.FromSeconds(30.0),
            HostReturn = TimeSpan.FromSeconds(45.0),
            PrivateStart = TimeSpan.FromSeconds(15.0),
            Search = TimeSpan.FromSeconds(600.0),
            MultiplayerRecoveryPass = TimeSpan.FromSeconds(15.0),
            MultiplayerRecoveryLateRule = LateRecoveryRule.CountAsFailed,
        };

        private static readonly IReadOnlyDictionary<ProjectileType, ProjectileTuning> Projectiles =
            new Dictionary<ProjectileType, ProjectileTuning>
            {
                [ProjectileType.Laser] = Laser,
                [ProjectileType.Mine] = Mine,
                [ProjectileType.Rocket] = Rocket,
            };

        private static readonly IReadOnlyDictionary<GameModeType, GameModeConfig> GameModes =
            new Dictionary<GameModeType, GameModeConfig>
            {
                [GameModeType.Deathmatch] = Deathmatch,
            };

        /// <summary>Tuning for a projectile type, falling back to the laser.</summary>
        public static ProjectileTuning Projectile(ProjectileType type)
            => Projectiles.TryGetValue(type, out var tuning) ? tuning : Laser;

        /// <summary>
        /// The rules of a game mode, falling back to Deathmatch for an unknown mode, as
        /// Godot's <c>Assets.game_mode</c> does.
        /// </summary>
        public static GameModeConfig GameMode(GameModeType type)
            => GameModes.TryGetValue(type, out var mode) ? mode : Deathmatch;
    }
}

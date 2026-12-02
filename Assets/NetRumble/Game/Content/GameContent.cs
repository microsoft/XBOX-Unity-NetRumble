// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Game/Content/AssetRegistry.cs at ff49202 (MIT).
// Ported from Godot NetRumble laser_fire.tres and rocket_fire.tres.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Game.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace NetRumble.Game.Content
{
    /// <summary>One sprite of a ship style.</summary>
    public enum ShipPart
    {
        Base = 0,
        Overlay = 1,
        Silhouette = 2,
    }

    /// <summary>How a quad material blends with what is under it.</summary>
    internal enum QuadBlend
    {
        Normal,
        Additive,
    }

    /// <summary>
    /// Loads the gameplay sprites, sounds and materials once, and gives them out by key.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The keys are MonoGame's <c>AssetRegistry</c> keys, which are Godot's <c>assets.gd</c>
    /// keys, so the code bases stay searchable against each other. Only gameplay content is
    /// loaded here: no menu art and no store logo. The music and the two menu sounds play
    /// from the start of the game, before a match loads this content, so they load on their
    /// own through <see cref="LoadMusic"/>, <see cref="LoadMenuScroll"/> and
    /// <see cref="LoadMenuSelect"/>.
    /// </para>
    /// <para>
    /// Everything loads at construction, as MonoGame's loading screen preloaded it. So a
    /// missing or wrongly imported file stops the start-up with its path, not a match.
    /// </para>
    /// </remarks>
    public sealed class GameContent : IDisposable
    {
        /// <summary>The folder, inside a <c>Resources</c> folder, that holds the NetRumble content.</summary>
        public const string ResourcesRoot = "NetRumble";

        /// <summary>The gameplay textures. The Editor importer finds them by this path.</summary>
        public const string TextureFolder = ResourcesRoot + "/Textures";

        private const string AudioFolder = ResourcesRoot + "/Audio";

        /// <summary>MonoGame's <c>AssetRegistry.MusicPath</c>, without the file extension.</summary>
        private const string MusicPath = "Music/OneStepBeyond";

        /// <summary>The "MenuScroll" row of MonoGame's <c>AssetRegistry.AudioPaths</c>.</summary>
        private const string MenuScrollPath = "Menu/Menu_Scroll";

        /// <summary>The "MenuSelect" row of MonoGame's <c>AssetRegistry.AudioPaths</c>.</summary>
        private const string MenuSelectPath = "Menu/Menu_Select";
        private const string ShaderPath = ResourcesRoot + "/Shaders/NetRumbleSprite";
        private const string LitBodyShaderPath = ResourcesRoot + "/Shaders/NetRumbleLitBody";

        /// <summary>The built-in font of Unity 2022.2 and later, so no font file is needed.</summary>
        private const string BuiltInFontName = "LegacyRuntime.ttf";

        /// <summary>
        /// The number of ship styles: ship art exists for styles 0 to 3.
        /// Another style uses the nearest one, as in Godot.
        /// </summary>
        public const int ShipStyleCount = 4;

        private static readonly int SourceBlendId = Shader.PropertyToID("_SrcBlend");
        private static readonly int DestinationBlendId = Shader.PropertyToID("_DstBlend");

        /// <summary>
        /// Texture key to path under <see cref="TextureFolder"/>: the gameplay rows of MonoGame's
        /// <c>AssetRegistry.TexturePaths</c>, without the file extension.
        /// </summary>
        private static readonly (string Key, string Path)[] TexturePaths =
        {
            ("Asteroid0", "Gameplay/Asteroids/Asteroid0"),
            ("Asteroid1", "Gameplay/Asteroids/Asteroid1"),
            ("Asteroid2", "Gameplay/Asteroids/Asteroid2"),
            ("Barrier_End", "Gameplay/Barriers/Barrier_End"),
            ("Barrier_Horizontal", "Gameplay/Barriers/Barrier_Horizontal"),
            ("Barrier_Vertical", "Gameplay/Barriers/Barrier_Vertical"),
            ("Particle_Default", "Gameplay/Particles/Particle_Default"),
            ("Particle_Spark", "Gameplay/Particles/Particle_Spark"),
            ("Particle_Smoke", "Gameplay/Particles/Particle_Smoke"),
            ("Projectile_Laser", "Gameplay/Projectiles/Projectile_Laser"),
            ("Projectile_Mine", "Gameplay/Projectiles/Projectile_Mine"),
            ("Projectile_Rocket", "Gameplay/Projectiles/Projectile_Rocket"),
            ("PowerUp_DoubleLaser", "Gameplay/PowerUps/PowerUp_DoubleLaser"),
            ("PowerUp_Rocket", "Gameplay/PowerUps/PowerUp_Rocket"),
            ("PowerUp_TripleLaser", "Gameplay/PowerUps/PowerUp_TripleLaser"),
            ("ShipShield_Base", "Gameplay/Ships/ShipShield/ShipShield_Base"),
            ("ShipShield_Move", "Gameplay/Ships/ShipShield/ShipShield_Move"),
            ("Ship0_Base", "Gameplay/Ships/Ship0/Ship0_Base"),
            ("Ship0_Overlay", "Gameplay/Ships/Ship0/Ship0_Overlay"),
            ("Ship0_Silhouette", "Gameplay/Ships/Ship0/Ship0_Silhouette"),
            ("Ship1_Base", "Gameplay/Ships/Ship1/Ship1_Base"),
            ("Ship1_Overlay", "Gameplay/Ships/Ship1/Ship1_Overlay"),
            ("Ship1_Silhouette", "Gameplay/Ships/Ship1/Ship1_Silhouette"),
            ("Ship2_Base", "Gameplay/Ships/Ship2/Ship2_Base"),
            ("Ship2_Overlay", "Gameplay/Ships/Ship2/Ship2_Overlay"),
            ("Ship2_Silhouette", "Gameplay/Ships/Ship2/Ship2_Silhouette"),
            ("Ship3_Base", "Gameplay/Ships/Ship3/Ship3_Base"),
            ("Ship3_Overlay", "Gameplay/Ships/Ship3/Ship3_Overlay"),
            ("Ship3_Silhouette", "Gameplay/Ships/Ship3/Ship3_Silhouette"),
        };

        /// <summary>
        /// Sound key to path under the audio folder: the gameplay rows of MonoGame's
        /// <c>AssetRegistry.AudioPaths</c>. No gameplay event plays "Rocket", in MonoGame or in
        /// Godot. The key stays for parity.
        /// </summary>
        private static readonly (string Key, string Path)[] SoundPaths =
        {
            ("AsteroidTouch", "Asteroid/Asteroid_Touch"),
            ("ExplosionLarge", "Explosion/Explosion_Large"),
            ("ExplosionMedium", "Explosion/Explosion_Medium"),
            ("ExplosionShockwave", "Explosion/Explosion_Shockwave"),
            ("PlayerSpawn", "Player/Player_Spawn"),
            ("PowerUpSpawn", "PowerUp/PowerUp_Spawn"),
            ("PowerUpTouch", "PowerUp/PowerUp_Touch"),
            ("Rocket", "Rocket/Rocket"),
        };

        /// <summary>
        /// The randomised sounds, from Godot's <c>AudioStreamRandomizer</c> resources. Both pick
        /// a clip uniformly and may repeat it (<c>playback_mode = 1</c>).
        /// </summary>
        private static readonly (string Key, string[] Paths, float RandomPitch)[] SoundVariants =
        {
            ("LaserFire", new[] { "Laser/Laser_Fire0", "Laser/Laser_Fire1", "Laser/Laser_Fire2" }, 1.05f),
            ("RocketFire", new[] { "Rocket/Rocket_Fire0", "Rocket/Rocket_Fire1" }, 1.05f),
        };

        private readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private readonly Sprite[] _shipSprites = new Sprite[ShipStyleCount * 3];
        private readonly Dictionary<string, SoundCue> _sounds =
            new Dictionary<string, SoundCue>(StringComparer.Ordinal);
        private readonly Dictionary<(Texture, QuadBlend), Material> _materials =
            new Dictionary<(Texture, QuadBlend), Material>();
        private readonly Shader _shader;

        private GameContent()
        {
            foreach (var (key, path) in TexturePaths)
            {
                _sprites.Add(key, Load<Sprite>(TextureFolder + "/" + path));
            }

            for (var style = 0; style < ShipStyleCount; style++)
            {
                _shipSprites[(style * 3) + (int)ShipPart.Base] = GetSprite("Ship" + style + "_Base");
                _shipSprites[(style * 3) + (int)ShipPart.Overlay] = GetSprite("Ship" + style + "_Overlay");
                _shipSprites[(style * 3) + (int)ShipPart.Silhouette] = GetSprite("Ship" + style + "_Silhouette");
            }

            foreach (var (key, path) in SoundPaths)
            {
                _sounds.Add(key, new SoundCue(key, new[] { LoadClip(path) }, 1.0f));
            }

            foreach (var (key, paths, randomPitch) in SoundVariants)
            {
                var clips = new AudioClip[paths.Length];

                for (var i = 0; i < paths.Length; i++)
                {
                    clips[i] = LoadClip(paths[i]);
                }

                _sounds.Add(key, new SoundCue(key, clips, randomPitch));
            }

            _shader = Load<Shader>(ShaderPath);

            // A device that cannot run the lit body shader keeps Unity's default sprite material on the bodies, so
            // they still show, unlit.
            var litBodyShader = Load<Shader>(LitBodyShaderPath);
            LitBodiesSupported = litBodyShader.isSupported;

            if (LitBodiesSupported)
            {
                ShipBodyMaterial = LitBodyMaterial(litBodyShader, "NetRumble Lit Ship Base", BodyLighting.Ship);
                SpaceObjectMaterial =
                    LitBodyMaterial(litBodyShader, "NetRumble Lit Space Object", BodyLighting.SpaceObject);
            }

            LabelFont = Resources.GetBuiltinResource<Font>(BuiltInFontName);

            if (LabelFont == null)
            {
                throw new InvalidOperationException($"Unity's built-in font {BuiltInFontName} is missing.");
            }
        }

        /// <summary>The font of the pickup labels: Unity's built-in font, so no font file is needed.</summary>
        public Font LabelFont { get; }

        /// <summary>
        /// Whether this device runs the lit body shader, <c>NetRumble/LitBody</c>. When it does not, the bodies keep
        /// Unity's default sprite material, so they still show, unlit.
        /// </summary>
        public bool LitBodiesSupported { get; }

        /// <summary>
        /// The lit material of the ship bases, or null when the device does not run the lit body shader.
        /// </summary>
        internal Material? ShipBodyMaterial { get; }

        /// <summary>
        /// The lit material of the asteroids, the mines and the power-ups, or null when the device does not run the lit
        /// body shader.
        /// </summary>
        internal Material? SpaceObjectMaterial { get; }

        /// <summary>Loads every gameplay sprite, sound and shader, and makes the lit materials.</summary>
        /// <exception cref="InvalidOperationException">A file is missing or has the wrong import type.</exception>
        public static GameContent Load() => new GameContent();

        /// <summary>
        /// The music: OneStepBeyond, MonoGame's <c>AssetRegistry.Music</c>. It imports as a streamed clip.
        /// </summary>
        /// <exception cref="InvalidOperationException">The file is missing or has the wrong import type.</exception>
        public static AudioClip LoadMusic() => LoadClip(MusicPath);

        /// <summary>The menu sound of a move of the focus or a change of a value.</summary>
        /// <exception cref="InvalidOperationException">The file is missing or has the wrong import type.</exception>
        public static AudioClip LoadMenuScroll() => LoadClip(MenuScrollPath);

        /// <summary>The menu sound of a press.</summary>
        /// <exception cref="InvalidOperationException">The file is missing or has the wrong import type.</exception>
        public static AudioClip LoadMenuSelect() => LoadClip(MenuSelectPath);

        /// <summary>The sprite with this texture key.</summary>
        /// <exception cref="KeyNotFoundException">No texture has the key.</exception>
        public Sprite GetSprite(string key)
            => _sprites.TryGetValue(key, out var sprite)
                ? sprite
                : throw new KeyNotFoundException($"Unknown texture key '{key}'.");

        /// <summary>The ship sprite of a style. Styles outside 0 to 3 use the nearest style.</summary>
        public Sprite GetShipSprite(int styleId, ShipPart part)
            => _shipSprites[(Math.Clamp(styleId, 0, ShipStyleCount - 1) * 3) + (int)part];

        /// <summary>The sound with this key.</summary>
        /// <exception cref="KeyNotFoundException">No sound has the key.</exception>
        public SoundCue GetSound(string key)
            => _sounds.TryGetValue(key, out var cue)
                ? cue
                : throw new KeyNotFoundException($"Unknown sound key '{key}'.");

        public void Dispose()
        {
            foreach (var material in _materials.Values)
            {
                DestroyMaterial(material);
            }

            _materials.Clear();
            DestroyMaterial(ShipBodyMaterial);
            DestroyMaterial(SpaceObjectMaterial);
        }

        /// <summary>
        /// The quad material for a texture and a blend. The content owns it, so every match
        /// shares it.
        /// </summary>
        internal Material QuadMaterial(Texture texture, QuadBlend blend)
        {
            if (_materials.TryGetValue((texture, blend), out var material))
            {
                return material;
            }

            material = new Material(_shader)
            {
                name = $"NetRumble {blend} {texture.name}",
                mainTexture = texture,
            };

            material.SetFloat(SourceBlendId, (float)BlendMode.SrcAlpha);
            material.SetFloat(
                DestinationBlendId,
                (float)(blend == QuadBlend.Additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));

            _materials.Add((texture, blend), material);
            return material;
        }

        private static AudioClip LoadClip(string path) => Load<AudioClip>(AudioFolder + "/" + path);

        private static Material LitBodyMaterial(Shader shader, string name, BodyLighting lighting)
        {
            var material = new Material(shader) { name = name };
            lighting.ApplyTo(material);
            return material;
        }

        private static void DestroyMaterial(Material? material)
        {
            if (material != null)
            {
                UnityEngine.Object.Destroy(material);
            }
        }

        private static T Load<T>(string path)
            where T : UnityEngine.Object
        {
            var asset = Resources.Load<T>(path);

            if (asset == null)
            {
                throw new InvalidOperationException(
                    $"NetRumble content is missing, or it is not imported as {typeof(T).Name}: Resources/{path}. " +
                    "Open the project in the Unity Editor once, so that the Editor imports "
                        + "Assets/NetRumble/Game/Resources.");
            }

            return asset;
        }
    }
}

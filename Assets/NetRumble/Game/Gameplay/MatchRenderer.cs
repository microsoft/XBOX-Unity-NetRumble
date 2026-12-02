// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Game/Gameplay/MatchRenderer.cs at ff49202 (MIT).
// Ported from Godot NetRumble ship.tscn, ship.gd, projectile.gd, power_up.tscn,
// power_up.gd, world.gd and barrier.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core;
using NetRumble.Core.Objects;
using NetRumble.Game.Content;
using NetRumble.Game.Rendering;
using UnityEngine;
using CoreVector2 = System.Numerics.Vector2;
using GameObject = UnityEngine.GameObject;
using Random = System.Random;

namespace NetRumble.Game.Gameplay
{
    /// <summary>
    /// Draws a <see cref="World"/> with pools of sprite renderers. Replaces the
    /// <c>Sprite2D</c> trees of Godot's <c>scenes/gameplay/entities/*.tscn</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each sprite scale and offset comes from those scene files, because the game core
    /// publishes no render data beyond what it derives from its own state.
    /// </para>
    /// <para>
    /// <b>Pools, sized at setup.</b> The renderers for asteroids, projectiles and pickups
    /// are sized from the world's own pools, so a match makes no new renderer. A pool grows
    /// only when a world reports more bodies than at setup, which the authority's world never
    /// does. Asteroids and projectiles take the next free renderer each frame. Ships and
    /// pickups keep one view for each body id, because a pickup label must not be written
    /// again each frame.
    /// </para>
    /// <para>
    /// <b>Sorting orders replace z_index.</b> See <see cref="DrawOrder"/>.
    /// </para>
    /// <para>
    /// <b>Lit bodies.</b> The ship bases, the asteroids, the mines and the power-ups draw with the lit materials of the
    /// content, as Godot gives its two lighting materials to those four sprites only. The other sprites keep Unity's
    /// default sprite material. A projectile slot changes its material only when it moves between a mine and a shot,
    /// and a device without the lit shader keeps the default material everywhere.
    /// </para>
    /// </remarks>
    internal sealed class MatchRenderer : IDisposable
    {
        private const float ShipBodyScale = 0.75f;
        private const float ShipThrusterScale = 0.26666668f;
        private const float ShipShieldScale = 0.2962963f;
        private const float ThrusterAlpha = 0.75f;

        /// <summary>One step of the invulnerability colour cycle: 1/5 s, as in Godot.</summary>
        private const float InvulnerabilitySegment = 0.2f;

        /// <summary>A shot's own colour moves this share of the way to its owner's colour.</summary>
        private const float ShotOwnerShare = 0.35f;

        private const float LabelPixelSize = 14.0f;

        /// <summary>The label's glyphs are made at twice their size, so they stay sharp in a big window.</summary>
        private const int LabelFontSize = 28;

        /// <summary>A TextMesh is a tenth of a world unit for each font pixel, at character size 1.</summary>
        private const float TextMeshUnitsPerFontPixel = 0.1f;

        /// <summary>The label box runs from 9 above to 15 below the pickup's centre.</summary>
        private const float LabelOffset = 3.0f;

        private const float LabelAlpha = 0.9f;

        /// <summary>
        /// The colour wheel of spawn protection. Godot's GREEN is pure green, and Unity's yellow is not pure yellow.
        /// </summary>
        private static readonly Color[] InvulnerabilityColors =
        {
            new Color(1.0f, 0.0f, 0.0f),
            new Color(1.0f, 1.0f, 0.0f),
            new Color(0.0f, 1.0f, 0.0f),
            new Color(0.0f, 1.0f, 1.0f),
            new Color(0.0f, 0.0f, 1.0f),
            new Color(1.0f, 0.0f, 1.0f),
            new Color(1.0f, 0.0f, 0.0f),
        };

        private readonly GameContent _content;
        private readonly Material _contrailMaterial;
        private readonly Transform _barrierParent;
        private readonly Transform _shipParent;
        private readonly Transform _powerUpParent;
        private readonly SpritePool _asteroids;
        private readonly SpritePool _projectiles;
        private readonly Dictionary<int, ShipView> _ships = new Dictionary<int, ShipView>();
        private readonly Dictionary<int, PowerUpView> _powerUps =
            new Dictionary<int, PowerUpView>(PickupRules.PowerUpPoolSize);
        private readonly SpriteSlot[] _caps = new SpriteSlot[4];

        /// <summary>Random first turns of the barrier caps, as Godot's barrier rolls them.</summary>
        private readonly float[] _capPhases = new float[4];

        private bool _barrierBuilt;
        private float _barrierSpin;
        private int _frame;

        public MatchRenderer(GameContent content, Transform parent, World world, Random random)
        {
            _content = content;
            _contrailMaterial = content.QuadMaterial(Texture2D.whiteTexture, QuadBlend.Normal);
            _barrierParent = CreateGroup("Barrier", parent);
            _shipParent = CreateGroup("Ships", parent);
            _asteroids = new SpritePool(
                "Asteroid",
                CreateGroup("Asteroids", parent),
                DrawOrder.Asteroids,
                WorldLayout.MaxAsteroids,
                content.SpaceObjectMaterial);
            _powerUpParent = CreateGroup("Power-Ups", parent);

            for (var i = 0; i < _capPhases.Length; i++)
            {
                _capPhases[i] = (float)(random.NextDouble() * Math.PI * 2.0);
            }

            // The world made its projectile and pickup pools at setup, so the renderer sizes its
            // own pools from them once here.
            var projectileBodies = 0;

            foreach (var body in world.GameObjects.Values)
            {
                if (body is Projectile)
                {
                    projectileBodies++;
                }
                else if (body is PowerUp powerUp && !_powerUps.ContainsKey(powerUp.UniqueId))
                {
                    _powerUps.Add(
                        powerUp.UniqueId,
                        new PowerUpView(_powerUpParent, _content.LabelFont, _content.SpaceObjectMaterial));
                }
            }

            // A projectile slot takes its material from the type that it shows each frame.
            _projectiles = new SpritePool(
                "Projectile",
                CreateGroup("Projectiles", parent),
                DrawOrder.Shots,
                projectileBodies,
                material: null);

            foreach (var ship in world.ShipValues)
            {
                ShipViewFor(ship);
            }
        }

        /// <summary>Keeps one contrail point for each ship. Call it after each simulation step.</summary>
        public void RecordStep(World world)
        {
            foreach (var ship in world.ShipValues)
            {
                ShipViewFor(ship).Contrail.Step(ship);
            }
        }

        /// <summary>Moves every renderer to the world's current state.</summary>
        public void Draw(World world, float delta)
        {
            _frame++;

            // Godot stops the cap spin with the simulation.
            if (IsSimulationRunning(world))
            {
                _barrierSpin += BarrierArt.BarrierRotationRadiansPerSecond * delta;
            }

            DrawBarrier(world);
            DrawShips(world);
            DrawAsteroids(world);
            DrawPowerUps(world);
            DrawProjectiles(world);
        }

        public void Dispose()
        {
            foreach (var view in _ships.Values)
            {
                view.Contrail.Dispose();
            }

            _ships.Clear();
        }

        private static Transform CreateGroup(string name, Transform parent)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            return group;
        }

        private static SpriteRenderer CreateSprite(string name, Transform parent, int sortingOrder)
        {
            var host = new GameObject(name);
            host.transform.SetParent(parent, false);

            var renderer = host.AddComponent<SpriteRenderer>();
            renderer.sortingOrder = sortingOrder;
            renderer.enabled = false;
            return renderer;
        }

        /// <summary>The bodies freeze together, so any ship tells whether the simulation runs.</summary>
        private static bool IsSimulationRunning(World world)
        {
            foreach (var ship in world.ShipValues)
            {
                return ship.SimulationRunning;
            }

            return false;
        }

        /// <summary>
        /// The tint of a shot: its owner's colour, or the weapon's own colour moved 35% toward
        /// the owner's, so each weapon reads as one player's, as in Godot. MonoGame multiplied
        /// the two colours. The shot's light has the same colour.
        /// </summary>
        internal static Color ShotTint(World world, Projectile projectile)
        {
            var owner = world.GetShipById(projectile.OwnerId);
            var ownerColor = owner is null ? Color.white : CoreSpace.ToColor(owner.ShipColor);
            var shotColor = projectile.Spec.ShotColor;

            return shotColor.A > 0 ? Color.Lerp(CoreSpace.ToColor(shotColor), ownerColor, ShotOwnerShare) : ownerColor;
        }

        /// <summary>
        /// Samples the looping spawn-protection colour cycle. Godot tweens between the colours,
        /// so this blends rather than steps.
        /// </summary>
        private static Color InvulnerabilityColor(float phase)
        {
            var segments = InvulnerabilityColors.Length - 1;
            var loop = segments * InvulnerabilitySegment;
            var t = phase % loop;

            if (t < 0.0f)
            {
                t += loop;
            }

            var index = Math.Min((int)(t / InvulnerabilitySegment), segments - 1);
            var local = (t - (index * InvulnerabilitySegment)) / InvulnerabilitySegment;
            return Color.Lerp(InvulnerabilityColors[index], InvulnerabilityColors[index + 1], local);
        }

        private static Color WithAlpha(Color color, float alpha)
            => new Color(color.r, color.g, color.b, color.a * alpha);

        private void DrawBarrier(World world)
        {
            if (!_barrierBuilt)
            {
                if (!world.IsBuilt || world.WorldWidth <= 0 || world.WorldHeight <= 0)
                {
                    return;
                }

                BuildBarrier(world.WorldWidth, world.WorldHeight);
            }

            for (var i = 0; i < _caps.Length; i++)
            {
                _caps[i].Transform.localRotation = CoreSpace.ToUnityRotation(_capPhases[i] + _barrierSpin);
            }
        }

        /// <summary>
        /// Lays the four tiled walls and the four corner caps out once, as <c>barrier.gd</c>
        /// does. Each wall's length is divided by the sprite scale, so the scaled sprite spans
        /// the side.
        /// </summary>
        private void BuildBarrier(int width, int height)
        {
            var scale = BarrierArt.BarrierSpriteScale;
            var horizontal = _content.GetSprite("Barrier_Horizontal");
            var vertical = _content.GetSprite("Barrier_Vertical");
            var spanX = MathF.Round(width / scale);
            var spanY = MathF.Round(height / scale);

            CreateWall(horizontal, new CoreVector2(width * 0.5f, 0.0f), new Vector2(spanX, horizontal.rect.height));
            CreateWall(horizontal, new CoreVector2(width * 0.5f, height), new Vector2(spanX, horizontal.rect.height));
            CreateWall(vertical, new CoreVector2(0.0f, height * 0.5f), new Vector2(vertical.rect.width, spanY));
            CreateWall(vertical, new CoreVector2(width, height * 0.5f), new Vector2(vertical.rect.width, spanY));

            var cap = _content.GetSprite("Barrier_End");
            var corners = new[]
            {
                new CoreVector2(0.0f, 0.0f),
                new CoreVector2(width, 0.0f),
                new CoreVector2(0.0f, height),
                new CoreVector2(width, height),
            };

            for (var i = 0; i < _caps.Length; i++)
            {
                var slot = new SpriteSlot("Cap", _barrierParent, DrawOrder.BarrierCaps);
                slot.Renderer.sprite = cap;
                slot.Transform.localPosition = CoreSpace.ToUnity(corners[i]);
                slot.Transform.localScale = new Vector3(scale, scale, 1.0f);
                slot.Renderer.enabled = true;
                _caps[i] = slot;
            }

            _barrierBuilt = true;
        }

        /// <param name="centre">The wall's centre, in core space.</param>
        /// <param name="size">The tiled area before the barrier scale, in texture pixels.</param>
        private void CreateWall(Sprite sprite, CoreVector2 centre, Vector2 size)
        {
            var wall = CreateSprite("Wall", _barrierParent, DrawOrder.BarrierWalls);
            wall.sprite = sprite;
            wall.drawMode = SpriteDrawMode.Tiled;
            wall.tileMode = SpriteTileMode.Continuous;
            wall.size = size;
            wall.transform.localPosition = CoreSpace.ToUnity(centre);
            wall.transform.localScale = new Vector3(BarrierArt.BarrierSpriteScale, BarrierArt.BarrierSpriteScale, 1.0f);
            wall.enabled = true;
        }

        private void DrawShips(World world)
        {
            foreach (var ship in world.ShipValues)
            {
                var view = ShipViewFor(ship);
                view.Frame = _frame;
                DrawShip(view, ship);
            }

            // A ship that left the world keeps its view, hidden.
            foreach (var view in _ships.Values)
            {
                if (view.Frame != _frame)
                {
                    view.Hide();
                }
            }
        }

        private ShipView ShipViewFor(Ship ship)
        {
            if (!_ships.TryGetValue(ship.UniqueId, out var view))
            {
                view = new ShipView(
                    _shipParent,
                    _contrailMaterial,
                    CoreSpace.ToColor(ship.ShipColor),
                    _content.ShipBodyMaterial);
                _ships.Add(ship.UniqueId, view);
            }

            return view;
        }

        private void DrawShip(ShipView view, Ship ship)
        {
            view.Contrail.Draw(ship);

            if (!ship.IsActive)
            {
                view.HideBody();
                return;
            }

            view.Root.SetPositionAndRotation(
                CoreSpace.ToUnity(ship.Position),
                CoreSpace.ToUnityRotation(ship.Rotation));
            view.SetStyle(_content, ship.ShipStyleId);

            // A cloaked ship fades, thruster and shield too, as Godot fades the whole node.
            // MonoGame did not fade the thruster.
            var cloak = ship.HasBuff(BuffType.Cloak) ? Ship.CloakAlpha : 1.0f;
            var shipColor = CoreSpace.ToColor(ship.ShipColor);

            view.Thruster.enabled = ship.IsThrusting;
            view.Thruster.color = WithAlpha(shipColor, ThrusterAlpha * cloak);
            view.Base.color = WithAlpha(shipColor, cloak);
            view.Base.enabled = true;
            view.Overlay.color = new Color(1.0f, 1.0f, 1.0f, cloak);
            view.Overlay.enabled = true;

            var shieldAlpha = ship.ShieldAlpha;
            view.Shield.enabled = shieldAlpha > 0.0f;

            if (shieldAlpha > 0.0f)
            {
                // Godot multiplies modulate (white at the shield alpha) by self_modulate: the
                // ship colour, or the colour cycle while spawn protection is up.
                var tint = ship.InvulnerabilityPhase is { } phase ? InvulnerabilityColor(phase) : shipColor;
                view.Shield.color = WithAlpha(tint, shieldAlpha * cloak);
            }
        }

        private void DrawAsteroids(World world)
        {
            _asteroids.BeginFrame();

            foreach (var asteroid in world.AsteroidValues)
            {
                if (!asteroid.IsActive)
                {
                    continue;
                }

                var slot = _asteroids.Next();
                slot.SetSprite(_content, asteroid.Tuning.TextureFor(asteroid.Variation));

                // The painted rock matches the collision circle: radius / texture_radius.
                var scale = asteroid.Radius / asteroid.Tuning.TextureRadius;
                slot.Show(asteroid.Position, asteroid.Rotation, scale, Color.white);
            }

            _asteroids.EndFrame();
        }

        private void DrawPowerUps(World world)
        {
            foreach (var powerUp in world.ActivePowerUpValues)
            {
                if (!powerUp.IsActive)
                {
                    continue;
                }

                if (!_powerUps.TryGetValue(powerUp.UniqueId, out var view))
                {
                    view = new PowerUpView(_powerUpParent, _content.LabelFont, _content.SpaceObjectMaterial);
                    _powerUps.Add(powerUp.UniqueId, view);
                }

                view.Frame = _frame;
                view.Show(_content, powerUp);
            }

            foreach (var view in _powerUps.Values)
            {
                if (view.Frame != _frame)
                {
                    view.Hide();
                }
            }
        }

        private void DrawProjectiles(World world)
        {
            _projectiles.BeginFrame();

            foreach (var projectile in world.ActiveProjectileValues)
            {
                if (!projectile.IsActive)
                {
                    continue;
                }

                var slot = _projectiles.Next();
                var isMine = projectile.ProjectileType == ProjectileType.Mine;
                slot.SetSprite(_content, projectile.Tuning.Texture);
                slot.Renderer.sortingOrder = isMine ? DrawOrder.Mines : DrawOrder.Shots;

                // Only the mines take light. A null material is the slot's own default sprite material.
                slot.UseMaterial(isMine ? _content.SpaceObjectMaterial : null);
                slot.Show(
                    projectile.Position,
                    projectile.Rotation + projectile.Tuning.SpriteRotation,
                    projectile.Spec.SpriteScale,
                    ShotTint(world, projectile));
            }

            _projectiles.EndFrame();
        }

        /// <summary>One pooled sprite renderer, the texture key it shows, and the material it draws with.</summary>
        private sealed class SpriteSlot
        {
            private readonly Material? _defaultMaterial;
            private string? _key;
            private Material? _material;

            public SpriteSlot(string name, Transform parent, int sortingOrder)
            {
                Renderer = CreateSprite(name, parent, sortingOrder);
                Transform = Renderer.transform;

                // Unity gives a new sprite renderer its default sprite material.
                _defaultMaterial = Renderer.sharedMaterial;
                _material = _defaultMaterial;
            }

            public SpriteRenderer Renderer { get; }

            public Transform Transform { get; }

            /// <summary>Looks the sprite up only when the key changes.</summary>
            public void SetSprite(GameContent content, string key)
            {
                if (ReferenceEquals(key, _key))
                {
                    return;
                }

                _key = key;
                Renderer.sprite = content.GetSprite(key);
            }

            public void Show(CoreVector2 position, float rotation, float scale, Color color)
            {
                Transform.SetPositionAndRotation(CoreSpace.ToUnity(position), CoreSpace.ToUnityRotation(rotation));
                Transform.localScale = new Vector3(scale, scale, 1.0f);
                Renderer.color = color;
                Renderer.enabled = true;
            }

            /// <summary>
            /// Draws with <paramref name="material"/>, or with the slot's default sprite material when it is null. The
            /// renderer changes only when the material changes, so a slot that keeps its kind costs nothing.
            /// </summary>
            public void UseMaterial(Material? material)
            {
                var wanted = material != null ? material : _defaultMaterial;

                if (ReferenceEquals(wanted, _material))
                {
                    return;
                }

                _material = wanted;
                Renderer.sharedMaterial = wanted;
            }
        }

        /// <summary>
        /// Sprite slots that the bodies of one kind take in turn each frame. The slots that no
        /// body took this frame hide.
        /// </summary>
        private sealed class SpritePool
        {
            private readonly List<SpriteSlot> _slots;
            private readonly string _name;
            private readonly Transform _parent;
            private readonly int _sortingOrder;
            private readonly Material? _material;
            private int _used;
            private int _usedBefore;

            /// <param name="material">The material of every slot, or null for Unity's default sprite material.</param>
            public SpritePool(string name, Transform parent, int sortingOrder, int capacity, Material? material)
            {
                _name = name;
                _parent = parent;
                _sortingOrder = sortingOrder;
                _material = material;
                _slots = new List<SpriteSlot>(capacity);

                for (var i = 0; i < capacity; i++)
                {
                    _slots.Add(CreateSlot());
                }
            }

            public void BeginFrame() => _used = 0;

            /// <summary>The next slot of this frame. The pool grows if a world has more bodies than at setup.</summary>
            public SpriteSlot Next()
            {
                if (_used == _slots.Count)
                {
                    _slots.Add(CreateSlot());
                }

                return _slots[_used++];
            }

            public void EndFrame()
            {
                for (var i = _used; i < _usedBefore; i++)
                {
                    _slots[i].Renderer.enabled = false;
                }

                _usedBefore = _used;
            }

            private SpriteSlot CreateSlot()
            {
                var slot = new SpriteSlot(_name, _parent, _sortingOrder);
                slot.UseMaterial(_material);
                return slot;
            }
        }

        /// <summary>The four sprites and the contrail of one ship.</summary>
        private sealed class ShipView
        {
            private int _style = -1;

            /// <param name="baseMaterial">The lit material of the ship's base,
            /// or null to keep Unity's default sprite material.</param>
            public ShipView(Transform parent, Material contrailMaterial, Color shipColor, Material? baseMaterial)
            {
                Root = new GameObject("Ship").transform;
                Root.SetParent(parent, false);

                Thruster = CreatePart("Thruster", DrawOrder.Thrusters, ShipThrusterScale);
                Thruster.transform.localRotation = Quaternion.Euler(0.0f, 0.0f, 180.0f);
                Base = CreatePart("Base", DrawOrder.ShipBases, ShipBodyScale);
                Overlay = CreatePart("Overlay", DrawOrder.ShipOverlays, ShipBodyScale);
                Shield = CreatePart("Shield", DrawOrder.ShipShields, ShipShieldScale);

                // Only the base takes light, as in Godot. The overlay, the thruster and the shield stay unlit.
                if (baseMaterial != null)
                {
                    Base.sharedMaterial = baseMaterial;
                }

                // The contrail is not a child of the ship, as Godot's is top level: its points
                // are world positions.
                Contrail = new ShipContrail(parent, contrailMaterial, shipColor);
            }

            public Transform Root { get; }

            public SpriteRenderer Thruster { get; }

            public SpriteRenderer Base { get; }

            public SpriteRenderer Overlay { get; }

            public SpriteRenderer Shield { get; }

            public ShipContrail Contrail { get; }

            /// <summary>The frame that last drew this view.</summary>
            public int Frame { get; set; }

            /// <summary>Sets the art of the ship style once, and again only if the style changes.</summary>
            public void SetStyle(GameContent content, int style)
            {
                if (style == _style)
                {
                    return;
                }

                _style = style;
                Thruster.sprite = content.GetSprite("ShipShield_Move");
                Base.sprite = content.GetShipSprite(style, ShipPart.Base);
                Overlay.sprite = content.GetShipSprite(style, ShipPart.Overlay);
                Shield.sprite = content.GetSprite("ShipShield_Base");
            }

            public void HideBody()
            {
                Thruster.enabled = false;
                Base.enabled = false;
                Overlay.enabled = false;
                Shield.enabled = false;
            }

            public void Hide()
            {
                HideBody();
                Contrail.Hide();
            }

            private SpriteRenderer CreatePart(string name, int sortingOrder, float scale)
            {
                var part = CreateSprite(name, Root, sortingOrder);
                part.transform.localScale = new Vector3(scale, scale, 1.0f);
                return part;
            }
        }

        /// <summary>A pickup's sprite and its label.</summary>
        private sealed class PowerUpView
        {
            private readonly SpriteSlot _sprite;
            private readonly TextMesh _label;
            private readonly MeshRenderer _labelRenderer;
            private string? _labelText;

            /// <param name="bodyMaterial">The lit material of the pickup's sprite,
            /// or null to keep Unity's default sprite material.</param>
            public PowerUpView(Transform parent, Font font, Material? bodyMaterial)
            {
                _sprite = new SpriteSlot("Power-Up", parent, DrawOrder.PowerUps);
                _sprite.UseMaterial(bodyMaterial);

                var labelHost = new GameObject("Label");
                labelHost.transform.SetParent(parent, false);

                // The font's own material draws a TextMesh, through a MeshRenderer.
                _labelRenderer = labelHost.AddComponent<MeshRenderer>();
                _label = labelHost.AddComponent<TextMesh>();
                _label.font = font;
                _label.fontSize = LabelFontSize;
                _label.characterSize = LabelPixelSize / (LabelFontSize * TextMeshUnitsPerFontPixel);
                _label.anchor = TextAnchor.MiddleCenter;
                _label.alignment = TextAlignment.Center;
                _label.color = new Color(1.0f, 1.0f, 1.0f, LabelAlpha);

                _labelRenderer.sharedMaterial = font.material;
                _labelRenderer.sortingOrder = DrawOrder.PowerUpLabels;
                _labelRenderer.enabled = false;
            }

            /// <summary>The frame that last drew this view.</summary>
            public int Frame { get; set; }

            /// <summary>
            /// Draws the pickup as a tinted shape with a short label. Three textures serve the
            /// thirty-two pickups, so the tint and the label carry the identity.
            /// </summary>
            public void Show(GameContent content, PowerUp powerUp)
            {
                var definition = powerUp.Definition;
                _sprite.SetSprite(content, definition.Texture);
                _sprite.Show(
                    powerUp.Position,
                    powerUp.Rotation,
                    powerUp.PulseScale,
                    CoreSpace.ToColor(definition.Tint));

                if (!ReferenceEquals(definition.Label, _labelText))
                {
                    _labelText = definition.Label;
                    _label.text = definition.Label;
                }

                // The label does not turn with the pickup, or it would be unreadable for most
                // of the spin.
                var position = CoreSpace.ToUnity(powerUp.Position);
                _label.transform.localPosition = new Vector3(position.x, position.y - LabelOffset, 0.0f);
                _labelRenderer.enabled = definition.Label.Length > 0;
            }

            public void Hide()
            {
                _sprite.Renderer.enabled = false;
                _labelRenderer.enabled = false;
            }
        }
    }
}

// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Game/Fx/Starfield.cs at ff49202 (MIT).
// Ported from Godot NetRumble starfield.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Game.Content;
using NetRumble.Game.Rendering;
using UnityEngine;
using CoreVector2 = System.Numerics.Vector2;
using Random = System.Random;

namespace NetRumble.Game.Fx
{
    /// <summary>
    /// The three-layer parallax starfield, ported through MonoGame from Godot's
    /// <c>scripts/fx/starfield.gd</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The stars are data, as in MonoGame, not three 1024 by 1024 textures as in Godot. Each
    /// layer is one mesh of 1 by 1 star quads that covers a grid of tiles. The grid has one
    /// tile more than the view on each axis, so moving the mesh by up to one tile covers
    /// every scroll position. A wider view builds the meshes again, once.
    /// </para>
    /// <para>
    /// A layer trails the camera by its scroll scale, and the drift comes from the clock, not
    /// from a sum of frame times. The seeds and the distributions are Godot's, but .NET's
    /// <see cref="Random"/> is not Godot's PCG32, so each star is somewhere else. The density
    /// and the brightness are the same.
    /// </para>
    /// </remarks>
    internal sealed class Starfield : IDisposable
    {
        /// <summary>The near-black blue that the whole game clears to.</summary>
        public static readonly Color32 BackgroundColor = new Color32(0, 0, 16, 255);

        private const float TileSize = 1024.0f;

        /// <summary>One lap of the drift circle takes 2 pi times this, about 188 seconds.</summary>
        private const float ParallaxPeriod = 30.0f;

        private const float ParallaxAmplitude = 2048.0f;

        private static readonly LayerDefinition[] LayerData =
        {
            new LayerDefinition("Near", 0.9f, 96, 1.0f, 101),
            new LayerDefinition("Mid", 0.55f, 88, 0.63f, 202),
            new LayerDefinition("Far", 0.25f, 72, 0.38f, 303),
        };

        private readonly Layer[] _layers = new Layer[LayerData.Length];
        private readonly Material _material;
        private readonly Transform _parent;
        private int _columns;
        private int _rows;
        private CoreVector2 _travelled;

        public Starfield(GameContent content, Transform parent)
        {
            _parent = parent;
            _material = content.QuadMaterial(Texture2D.whiteTexture, QuadBlend.Normal);

            for (var i = 0; i < LayerData.Length; i++)
            {
                _layers[i] = new Layer(LayerData[i].ScrollScale, BuildStars(LayerData[i]));
            }
        }

        /// <summary>
        /// Samples the drift orbit. <paramref name="clockSeconds"/> is the time since start-up,
        /// not a frame time, as Godot reads <c>Time.get_ticks_msec</c>.
        /// </summary>
        public void Update(float clockSeconds)
        {
            var t = clockSeconds / ParallaxPeriod;

            // The -1 starts the orbit at the origin, so the field opens where it was built.
            _travelled = new CoreVector2(MathF.Cos(t) - 1.0f, MathF.Sin(t)) * ParallaxAmplitude;
        }

        /// <summary>Places each layer behind the view.</summary>
        public void Draw(ViewArea view)
        {
            EnsureGrid(view.HalfWidth * 2.0f, view.HalfHeight * 2.0f);

            var viewLeft = view.Centre.X - view.HalfWidth;
            var viewTop = view.Centre.Y - view.HalfHeight;

            for (var i = 0; i < _layers.Length; i++)
            {
                var layer = _layers[i];

                // Parallax2D moves a layer by scroll_scale times the camera and wraps it each
                // tile; Godot's starfield script scales the drift by the same factor.
                var offset = -(view.Centre + _travelled) * layer.ScrollScale;
                var left = viewLeft + Wrap(offset.X);
                var top = viewTop + Wrap(offset.Y);

                layer.Mesh!.Transform.localPosition = new Vector3(left, -top, 0.0f);
            }
        }

        public void Dispose()
        {
            foreach (var layer in _layers)
            {
                layer.Mesh?.Dispose();
            }
        }

        /// <summary>Brings a layer origin into [-TileSize, 0), so the grid starts one tile off the top left.</summary>
        private static float Wrap(float value)
        {
            var wrapped = value % TileSize;
            return wrapped >= 0.0f ? wrapped - TileSize : wrapped;
        }

        private static Star[] BuildStars(LayerDefinition definition)
        {
            var random = new Random(definition.Seed);
            var stars = new List<Star>(definition.Count * 2);

            for (var i = 0; i < definition.Count; i++)
            {
                var x = random.Next(0, (int)TileSize);
                var y = random.Next(0, (int)TileSize);
                var brightness = 0.55f + ((float)random.NextDouble() * 0.45f);
                var alpha = definition.Alpha * brightness;
                stars.Add(new Star(x, y, alpha));

                // Godot gives 18% of the stars a dimmer neighbour on the right, so a field of
                // single pixels does not read as noise.
                if (random.NextDouble() < 0.18 && x + 1 < TileSize)
                {
                    stars.Add(new Star(x + 1, y, alpha * 0.7f));
                }
            }

            return stars.ToArray();
        }

        /// <summary>Builds the layer meshes again when the view needs more tiles than they hold.</summary>
        private void EnsureGrid(float viewWidth, float viewHeight)
        {
            var columns = (int)MathF.Ceiling(viewWidth / TileSize) + 1;
            var rows = (int)MathF.Ceiling(viewHeight / TileSize) + 1;

            if (columns <= _columns && rows <= _rows)
            {
                return;
            }

            _columns = Math.Max(columns, _columns);
            _rows = Math.Max(rows, _rows);

            for (var i = 0; i < _layers.Length; i++)
            {
                var layer = _layers[i];
                layer.Mesh?.Dispose();

                var mesh = new QuadMesh(
                    $"Starfield {LayerData[i].Name}",
                    _parent,
                    new QuadLayer(_material, DrawOrder.Starfield),
                    Math.Min(layer.Stars.Length * _columns * _rows, QuadMesh.MaxCapacity));

                for (var column = 0; column < _columns; column++)
                {
                    for (var row = 0; row < _rows; row++)
                    {
                        foreach (var star in layer.Stars)
                        {
                            // A star is one design pixel; its top-left corner sits on the point.
                            var left = (column * TileSize) + star.X;
                            var top = (row * TileSize) + star.Y;
                            mesh.AddRect(new Rect(left, -(top + 1.0f), 1.0f, 1.0f), star.Color);
                        }
                    }
                }

                mesh.Upload();
                layer.Mesh = mesh;
            }
        }

        private readonly struct LayerDefinition
        {
            public LayerDefinition(string name, float scrollScale, int count, float alpha, int seed)
            {
                Name = name;
                ScrollScale = scrollScale;
                Count = count;
                Alpha = alpha;
                Seed = seed;
            }

            public string Name { get; }

            public float ScrollScale { get; }

            public int Count { get; }

            public float Alpha { get; }

            public int Seed { get; }
        }

        private readonly struct Star
        {
            public Star(int x, int y, float alpha)
            {
                X = x;
                Y = y;
                Color = new Color(1.0f, 1.0f, 1.0f, alpha);
            }

            public int X { get; }

            public int Y { get; }

            public Color32 Color { get; }
        }

        private sealed class Layer
        {
            public Layer(float scrollScale, Star[] stars)
            {
                ScrollScale = scrollScale;
                Stars = stars;
            }

            public float ScrollScale { get; }

            public Star[] Stars { get; }

            public QuadMesh? Mesh { get; set; }
        }
    }
}

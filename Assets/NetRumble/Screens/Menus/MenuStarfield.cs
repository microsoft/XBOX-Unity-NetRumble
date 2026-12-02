// The drifting three-layer starfield behind the sign-in screen, drawn as uGUI quads at the camera origin.
// MonoGame NetRumble Fx/Starfield.cs:46-186 (tile 1024, period 30, amplitude 2048, the layer data and the star
// placement) and Fx/MenuBackdrop.cs:27-49 (the menu draws it at the camera origin, over the ScreenBackground fill).
#nullable enable

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Menus
{
    /// <summary>The drifting starfield of the menus, which fills its rectangle.</summary>
    /// <remarks>
    /// <para>
    /// Each star is one design pixel, placed from the top left of the rectangle,
    /// and each layer repeats every 1024 design pixels. The drift comes from the real
    /// time since start-up, so the sky does not jump when one screen replaces another.
    /// </para>
    /// <para>
    /// The game's own starfield (Game.Fx.Starfield) draws world meshes for the match camera and is internal to the game
    /// assembly, so the menus keep this copy of the same data in screen space.
    /// </para>
    /// </remarks>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class MenuStarfield : MaskableGraphic
    {
        private const float TileSize = 1024f;
        private const float ParallaxPeriod = 30f;
        private const float ParallaxAmplitude = 2048f;

        private static readonly LayerDefinition[] LayerData =
        {
            new LayerDefinition(0.9f, 96, 1f, 101),
            new LayerDefinition(0.55f, 88, 0.63f, 202),
            new LayerDefinition(0.25f, 72, 0.38f, 303),
        };

        private Layer[]? _layers;

        /// <summary>Adds the starfield under <paramref name="parent"/>, filling it.</summary>
        public static void Create(RectTransform parent)
        {
            var field = ScreenShapes.Area(parent, "Starfield").gameObject.AddComponent<MenuStarfield>();
            field.raycastTarget = false;
        }

        private void Update() => SetVerticesDirty();

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            _layers ??= BuildLayers();

            var box = rectTransform.rect;
            var t = Time.realtimeSinceStartup / ParallaxPeriod;

            // The -1 on the cosine starts the orbit at the origin (Starfield.cs:92-94).
            var travelled = new Vector2(Mathf.Cos(t) - 1f, Mathf.Sin(t)) * ParallaxAmplitude;

            foreach (var layer in _layers)
            {
                var offset = -travelled * layer.ScrollScale;

                for (var x = Wrap(offset.x); x < box.width; x += TileSize)
                {
                    for (var y = Wrap(offset.y); y < box.height; y += TileSize)
                    {
                        foreach (var star in layer.Stars)
                        {
                            // Design pixels down from the top, as MonoGame draws them.
                            var left = box.xMin + x + star.Position.x;
                            var top = box.yMax - (y + star.Position.y);
                            AddPixel(vh, left, top, star.Colour);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Brings a layer origin into [-TileSize, 0), so the tiles always cover the rectangle (Starfield.cs:154-158).
        /// </summary>
        private static float Wrap(float value)
        {
            var wrapped = value % TileSize;
            return wrapped >= 0f ? wrapped - TileSize : wrapped;
        }

        private static void AddPixel(VertexHelper vh, float left, float top, Color32 colour)
        {
            var first = vh.currentVertCount;
            vh.AddVert(new Vector3(left, top - 1f), colour, Vector2.zero);
            vh.AddVert(new Vector3(left, top), colour, Vector2.zero);
            vh.AddVert(new Vector3(left + 1f, top), colour, Vector2.zero);
            vh.AddVert(new Vector3(left + 1f, top - 1f), colour, Vector2.zero);
            vh.AddTriangle(first, first + 1, first + 2);
            vh.AddTriangle(first + 2, first + 3, first);
        }

        private static Layer[] BuildLayers()
        {
            var layers = new Layer[LayerData.Length];

            for (var i = 0; i < LayerData.Length; i++)
            {
                layers[i] = BuildLayer(LayerData[i]);
            }

            return layers;
        }

        /// <summary>The stars of one layer, with MonoGame's seed and draws (Starfield.cs:160-186).</summary>
        private static Layer BuildLayer(LayerDefinition definition)
        {
            var random = new System.Random(definition.Seed);
            var stars = new List<Star>(definition.Count);

            for (var i = 0; i < definition.Count; i++)
            {
                var x = random.Next(0, (int)TileSize);
                var y = random.Next(0, (int)TileSize);
                var brightness = 0.55f + ((float)random.NextDouble() * 0.45f);
                var alpha = definition.Alpha * brightness;
                stars.Add(new Star(new Vector2(x, y), new Color(1f, 1f, 1f, alpha)));

                if (random.NextDouble() < 0.18 && x + 1 < TileSize)
                {
                    stars.Add(new Star(new Vector2(x + 1, y), new Color(1f, 1f, 1f, alpha * 0.7f)));
                }
            }

            return new Layer(definition.ScrollScale, stars.ToArray());
        }

        private readonly struct LayerDefinition
        {
            public LayerDefinition(float scrollScale, int count, float alpha, int seed)
            {
                ScrollScale = scrollScale;
                Count = count;
                Alpha = alpha;
                Seed = seed;
            }

            public float ScrollScale { get; }

            public int Count { get; }

            public float Alpha { get; }

            public int Seed { get; }
        }

        private readonly struct Star
        {
            public Star(Vector2 position, Color32 colour)
            {
                Position = position;
                Colour = colour;
            }

            public Vector2 Position { get; }

            public Color32 Colour { get; }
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
        }
    }
}

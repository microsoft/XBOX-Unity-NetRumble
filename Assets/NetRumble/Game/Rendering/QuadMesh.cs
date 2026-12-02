#nullable enable

using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace NetRumble.Game.Rendering
{
    /// <summary>How the quads of a <see cref="QuadMesh"/> draw: their material and their sorting order.</summary>
    internal readonly struct QuadLayer
    {
        public QuadLayer(Material material, int sortingOrder)
        {
            Material = material;
            SortingOrder = sortingOrder;
        }

        public Material Material { get; }

        public int SortingOrder { get; }
    }

    /// <summary>
    /// One renderer of textured quads, written again from arrays of a fixed size.
    /// </summary>
    /// <remarks>
    /// It takes the place of MonoGame's <c>SpriteBatch</c> for the things whose count
    /// changes each frame: the particles, the reticle and the screen flash. The starfield
    /// writes its quads once. The arrays get their size at setup, so writing and uploading
    /// the quads allocates no managed memory.
    /// </remarks>
    internal sealed class QuadMesh : IDisposable
    {
        /// <summary>A 16-bit index buffer reaches 65,536 vertices, and a quad uses four.</summary>
        public const int MaxCapacity = 16384;

        /// <summary>Big enough that Unity never culls the mesh, wherever the camera is.</summary>
        private static readonly Bounds Unbounded = new Bounds(Vector3.zero, new Vector3(1.0e6f, 1.0e6f, 1.0e3f));

        private readonly Vector3[] _positions;
        private readonly Vector2[] _uvs;
        private readonly Color32[] _colors;
        private readonly int[] _indices;
        private readonly Mesh _mesh;
        private readonly MeshRenderer _renderer;
        private int _count;

        /// <param name="capacity">The most quads that the mesh holds.</param>
        public QuadMesh(string name, Transform parent, QuadLayer layer, int capacity)
        {
            if (capacity < 1 || capacity > MaxCapacity)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(capacity),
                    capacity,
                    "A quad mesh holds 1 to 16,384 quads.");
            }

            Capacity = capacity;
            _positions = new Vector3[capacity * 4];
            _uvs = new Vector2[capacity * 4];
            _colors = new Color32[capacity * 4];
            _indices = new int[capacity * 6];

            for (var quad = 0; quad < capacity; quad++)
            {
                var vertex = quad * 4;
                var index = quad * 6;

                // Bottom left, top left, top right, bottom right. The shaders cull nothing,
                // so the winding does not matter.
                _uvs[vertex] = new Vector2(0.0f, 0.0f);
                _uvs[vertex + 1] = new Vector2(0.0f, 1.0f);
                _uvs[vertex + 2] = new Vector2(1.0f, 1.0f);
                _uvs[vertex + 3] = new Vector2(1.0f, 0.0f);

                _indices[index] = vertex;
                _indices[index + 1] = vertex + 1;
                _indices[index + 2] = vertex + 2;
                _indices[index + 3] = vertex;
                _indices[index + 4] = vertex + 2;
                _indices[index + 5] = vertex + 3;
            }

            _mesh = new Mesh { name = name };
            _mesh.MarkDynamic();

            var host = new GameObject(name);
            host.transform.SetParent(parent, false);
            host.AddComponent<MeshFilter>().sharedMesh = _mesh;

            _renderer = host.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = layer.Material;
            _renderer.sortingOrder = layer.SortingOrder;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _renderer.enabled = false;
        }

        /// <summary>The most quads that the mesh holds.</summary>
        public int Capacity { get; }

        /// <summary>The transform of the renderer. The quads are in its local space.</summary>
        public Transform Transform => _renderer.transform;

        /// <summary>Removes every quad. <see cref="Upload"/> then hides the renderer.</summary>
        public void Clear() => _count = 0;

        /// <summary>
        /// Adds a quad of the given half size around <paramref name="centre"/>, turned so that
        /// its width runs along <paramref name="axis"/>, a unit vector.
        /// </summary>
        /// <returns>False when the mesh is full. The quad is then left out.</returns>
        public bool Add(Vector2 centre, Vector2 halfSize, Vector2 axis, Color32 color)
        {
            if (_count >= Capacity)
            {
                return false;
            }

            var rightX = axis.x * halfSize.x;
            var rightY = axis.y * halfSize.x;
            var upX = -axis.y * halfSize.y;
            var upY = axis.x * halfSize.y;
            var vertex = _count * 4;

            _positions[vertex] = new Vector3(centre.x - rightX - upX, centre.y - rightY - upY, 0.0f);
            _positions[vertex + 1] = new Vector3(centre.x - rightX + upX, centre.y - rightY + upY, 0.0f);
            _positions[vertex + 2] = new Vector3(centre.x + rightX + upX, centre.y + rightY + upY, 0.0f);
            _positions[vertex + 3] = new Vector3(centre.x + rightX - upX, centre.y + rightY - upY, 0.0f);
            SetColor(vertex, color);
            _count++;
            return true;
        }

        /// <summary>Adds a quad that is not turned.</summary>
        /// <returns>False when the mesh is full. The quad is then left out.</returns>
        public bool AddRect(Rect rect, Color32 color)
        {
            if (_count >= Capacity)
            {
                return false;
            }

            var vertex = _count * 4;
            _positions[vertex] = new Vector3(rect.xMin, rect.yMin, 0.0f);
            _positions[vertex + 1] = new Vector3(rect.xMin, rect.yMax, 0.0f);
            _positions[vertex + 2] = new Vector3(rect.xMax, rect.yMax, 0.0f);
            _positions[vertex + 3] = new Vector3(rect.xMax, rect.yMin, 0.0f);
            SetColor(vertex, color);
            _count++;
            return true;
        }

        /// <summary>Gives the quads to the GPU, and shows the renderer only when it has quads.</summary>
        public void Upload()
        {
            _renderer.enabled = _count > 0;

            if (_count == 0)
            {
                return;
            }

            var vertexCount = _count * 4;

            // Clear first: a vertex count smaller than the indices of the last frame is an
            // error until the new indices arrive.
            _mesh.Clear(true);
            _mesh.SetVertices(_positions, 0, vertexCount);
            _mesh.SetUVs(0, _uvs, 0, vertexCount);
            _mesh.SetColors(_colors, 0, vertexCount);
            _mesh.SetIndices(_indices, 0, _count * 6, MeshTopology.Triangles, 0, false);
            _mesh.bounds = Unbounded;
        }

        public void Dispose()
        {
            if (_mesh != null)
            {
                UnityEngine.Object.Destroy(_mesh);
            }

            if (_renderer != null)
            {
                UnityEngine.Object.Destroy(_renderer.gameObject);
            }
        }

        private void SetColor(int vertex, Color32 color)
        {
            _colors[vertex] = color;
            _colors[vertex + 1] = color;
            _colors[vertex + 2] = color;
            _colors[vertex + 3] = color;
        }
    }
}

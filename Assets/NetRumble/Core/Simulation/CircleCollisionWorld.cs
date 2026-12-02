// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Simulation/CircleCollisionWorld.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Collections.Generic;
using System.Numerics;
using NetRumble.Core.Collections;
using NetRumble.Core.Objects;

namespace NetRumble.Core.Simulation
{
    /// <summary>
    /// The physics solver, standing in for Godot's 2D physics server: MonoGame's circle
    /// physics in plain C#.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every collider in NetRumble is a circle, gravity is off and rotation is locked. The
    /// Godot scenes gave all bouncing bodies a <c>PhysicsMaterial</c> of
    /// <c>bounce = 1.0, friction = 0.0</c>, so the whole solver is a perfectly elastic,
    /// frictionless impulse between two circles.
    /// </para>
    /// <para>
    /// <b>Contact semantics.</b> Godot's <c>body_entered</c> fires when a contact
    /// <em>begins</em>, not while it persists. Contact pairs are therefore tracked across
    /// steps and callbacks are raised only for pairs that were not touching last step.
    /// </para>
    /// <para>
    /// <b>Walls.</b> The Godot barrier used four 400-unit-thick slabs outside the play area.
    /// Here the bounds are enforced as a constraint on the body's centre instead, which
    /// cannot be tunnelled at any speed and needs no thickness at all.
    /// </para>
    /// <para>
    /// The solver keeps all of its storage between steps, and the constructor gives it room
    /// for the most bodies the world can hold, so a step allocates nothing. Two cases can
    /// still grow it. A step in which more pairs touch than there are bodies grows the
    /// contact sets once. A body outside the walls gets a new grid bucket for each cell it
    /// enters there. Only a pickup lacks the wall mask.
    /// </para>
    /// </remarks>
    internal sealed class CircleCollisionWorld
    {
        /// <summary>
        /// Broadphase cell size. The largest collider in the game is a huge asteroid at
        /// radius 96, so at 256 a body spans at most two cells on each axis.
        /// </summary>
        private const float CellSize = 256.0f;

        private readonly Dictionary<long, List<GameObject>> _grid = new Dictionary<long, List<GameObject>>();
        private readonly List<GameObject> _simulating;
        private readonly List<(GameObject A, GameObject B)> _pendingContacts;
        private readonly List<GameObject> _pendingWallContacts;

        private HashSet<long> _previousPairs;
        private HashSet<long> _currentPairs;
        private HashSet<int> _previousWallTouches;
        private HashSet<int> _currentWallTouches;

        /// <param name="width">The width of the play area.</param>
        /// <param name="height">The height of the play area.</param>
        /// <param name="bodyCapacity">
        /// The most bodies the world can hold. A step lists each body at most once, and a grid
        /// cell can hold every body. The contact pairs get the same room: one pair per body.
        /// </param>
        public CircleCollisionWorld(float width, float height, int bodyCapacity)
        {
            Width = width;
            Height = height;

            _simulating = new List<GameObject>(bodyCapacity);
            _pendingWallContacts = new List<GameObject>(bodyCapacity);
            _previousWallTouches = new HashSet<int>(bodyCapacity);
            _currentWallTouches = new HashSet<int>(bodyCapacity);
            _pendingContacts = new List<(GameObject A, GameObject B)>(bodyCapacity);
            _previousPairs = new HashSet<long>(bodyCapacity);
            _currentPairs = new HashSet<long>(bodyCapacity);
            PreallocateGrid(bodyCapacity);
            DictionaryValues.Prepare(_grid);
        }

        public float Width { get; }

        public float Height { get; }

        /// <summary>
        /// Advances every active body and dispatches the resulting contacts.
        /// </summary>
        /// <remarks>
        /// Ordering matches the Godot frame: gameplay <c>Tick</c> has already run by the time
        /// this is called, positions integrate, the solver resolves, and only then are contact
        /// callbacks raised - so a handler reading <see cref="GameObject.PreStepVelocity"/>
        /// sees the approach speed rather than the post-bounce one.
        /// </remarks>
        public void Step(IReadOnlyList<GameObject> bodies, float delta)
        {
            _simulating.Clear();

            for (var i = 0; i < bodies.Count; i++)
            {
                var body = bodies[i];

                if (!body.IsSimulating)
                {
                    continue;
                }

                body.PreStepVelocity = body.Velocity;
                body.Position += body.Velocity * delta;
                _simulating.Add(body);
            }

            _pendingContacts.Clear();
            _pendingWallContacts.Clear();
            _currentPairs.Clear();
            _currentWallTouches.Clear();

            ResolveWalls();
            ResolvePairs();

            // Callbacks run after every impulse has been applied, so a handler that destroys
            // or repositions a body cannot corrupt the solve in progress.
            foreach (var body in _pendingWallContacts)
            {
                body.OnWallContact();
            }

            foreach (var (a, b) in _pendingContacts)
            {
                // Both bodies must still be live. Handlers earlier in this same loop
                // routinely deactivate bodies, and Godot's own dispatch refused to deliver a
                // contact involving an inactive body.
                if (!a.IsActive || !b.IsActive)
                {
                    continue;
                }

                a.OnContact(b);

                if (a.IsActive && b.IsActive)
                {
                    b.OnContact(a);
                }
            }

            (_previousPairs, _currentPairs) = (_currentPairs, _previousPairs);
            (_previousWallTouches, _currentWallTouches) = (_currentWallTouches, _previousWallTouches);
        }

        /// <summary>Forgets all contact history, for a new round.</summary>
        public void Reset()
        {
            _previousPairs.Clear();
            _currentPairs.Clear();
            _previousWallTouches.Clear();
            _currentWallTouches.Clear();

            foreach (var bucket in _grid.Values)
            {
                bucket.Clear();
            }
        }

        /// <summary>
        /// Keeps bodies inside the play area, reflecting velocity for a perfectly elastic
        /// bounce.
        /// </summary>
        private void ResolveWalls()
        {
            foreach (var body in _simulating)
            {
                if ((body.CollisionMask & CollisionLayer.Walls) == 0)
                {
                    continue;
                }

                var radius = body.Radius;
                var position = body.Position;
                var velocity = body.Velocity;
                var touched = false;

                if (position.X - radius < 0.0f)
                {
                    position.X = radius;
                    velocity.X = MathF.Abs(velocity.X);
                    touched = true;
                }
                else if (position.X + radius > Width)
                {
                    position.X = Width - radius;
                    velocity.X = -MathF.Abs(velocity.X);
                    touched = true;
                }

                if (position.Y - radius < 0.0f)
                {
                    position.Y = radius;
                    velocity.Y = MathF.Abs(velocity.Y);
                    touched = true;
                }
                else if (position.Y + radius > Height)
                {
                    position.Y = Height - radius;
                    velocity.Y = -MathF.Abs(velocity.Y);
                    touched = true;
                }

                if (!touched)
                {
                    continue;
                }

                body.Position = position;
                body.Velocity = velocity;
                _currentWallTouches.Add(body.UniqueId);

                if (!_previousWallTouches.Contains(body.UniqueId))
                {
                    _pendingWallContacts.Add(body);
                }
            }
        }

        private void ResolvePairs()
        {
            BuildGrid();

            foreach (var a in _simulating)
            {
                var minX = CellIndex(a.Position.X - a.Radius);
                var maxX = CellIndex(a.Position.X + a.Radius);
                var minY = CellIndex(a.Position.Y - a.Radius);
                var maxY = CellIndex(a.Position.Y + a.Radius);

                for (var cy = minY; cy <= maxY; cy++)
                {
                    for (var cx = minX; cx <= maxX; cx++)
                    {
                        if (!_grid.TryGetValue(CellKey(cx, cy), out var bucket))
                        {
                            continue;
                        }

                        foreach (var b in bucket)
                        {
                            // Ordering by id both halves the work and guarantees a pair
                            // spanning several shared cells is only considered once.
                            if (a.UniqueId >= b.UniqueId || !ShouldCollide(a, b))
                            {
                                continue;
                            }

                            TryResolve(a, b);
                        }
                    }
                }
            }
        }

        private void BuildGrid()
        {
            foreach (var bucket in _grid.Values)
            {
                bucket.Clear();
            }

            foreach (var body in _simulating)
            {
                var minX = CellIndex(body.Position.X - body.Radius);
                var maxX = CellIndex(body.Position.X + body.Radius);
                var minY = CellIndex(body.Position.Y - body.Radius);
                var maxY = CellIndex(body.Position.Y + body.Radius);

                for (var cy = minY; cy <= maxY; cy++)
                {
                    for (var cx = minX; cx <= maxX; cx++)
                    {
                        BucketAt(cx, cy).Add(body);
                    }
                }
            }
        }

        /// <summary>
        /// Creates every bucket that a body inside the walls can touch, each with room for
        /// every body, so the broadphase does not allocate during play. A body that leaves the
        /// play area still gets a bucket from <see cref="BucketAt"/>.
        /// </summary>
        private void PreallocateGrid(int bucketCapacity)
        {
            var lastX = CellIndex(Width);
            var lastY = CellIndex(Height);

            for (var cy = -1; cy <= lastY; cy++)
            {
                for (var cx = -1; cx <= lastX; cx++)
                {
                    _grid[CellKey(cx, cy)] = new List<GameObject>(bucketCapacity);
                }
            }
        }

        private List<GameObject> BucketAt(int cx, int cy)
        {
            var key = CellKey(cx, cy);

            if (!_grid.TryGetValue(key, out var bucket))
            {
                bucket = new List<GameObject>();
                _grid[key] = bucket;
            }

            return bucket;
        }

        /// <summary>
        /// Godot pairs two bodies when <em>either</em> one's mask covers the other's layer.
        /// </summary>
        /// <remarks>
        /// The OR rather than AND is load-bearing: power-ups mask against ships, but ships do
        /// not mask against pickups, so an AND would stop every power-up from being collectable.
        /// </remarks>
        private static bool ShouldCollide(GameObject a, GameObject b)
            => ((a.CollisionMask & b.CollisionLayer) != 0 || (b.CollisionMask & a.CollisionLayer) != 0)
                && !a.IsExemptFrom(b);

        private void TryResolve(GameObject a, GameObject b)
        {
            var delta = b.Position - a.Position;
            var combined = a.Radius + b.Radius;
            var distanceSquared = delta.LengthSquared();

            if (distanceSquared >= combined * combined)
            {
                return;
            }

            var key = PairKey(a.UniqueId, b.UniqueId);

            // The pair set is also the per-step dedupe. Two bodies that share several grid
            // cells are handed to this method once per shared cell, and the overlap test
            // above does not reliably stop the repeats once the first call has depenetrated
            // them. Without this, OnContact would fire twice and ram damage would double.
            if (!_currentPairs.Add(key))
            {
                return;
            }

            if (!_previousPairs.Contains(key))
            {
                _pendingContacts.Add((a, b));
            }

            if (((a.CollisionLayer | b.CollisionLayer) & CollisionLayer.Pickups) != 0)
            {
                return;
            }

            var distance = MathF.Sqrt(distanceSquared);

            // Two bodies spawned exactly on top of each other have no defined separation
            // axis; pick one so they push apart instead of dividing by zero.
            var normal = distance > 1e-6f ? delta / distance : new Vector2(0.0f, -1.0f);

            var inverseMassA = a.Mass > 0.0f ? 1.0f / a.Mass : 0.0f;
            var inverseMassB = b.Mass > 0.0f ? 1.0f / b.Mass : 0.0f;
            var inverseMassSum = inverseMassA + inverseMassB;

            if (inverseMassSum <= 0.0f)
            {
                return;
            }

            // Push the overlap out, split by inverse mass so the lighter body moves further.
            var penetration = combined - distance;
            var correction = normal * (penetration / inverseMassSum);
            a.Position -= correction * inverseMassA;
            b.Position += correction * inverseMassB;

            var relativeVelocity = Vector2.Dot(b.Velocity - a.Velocity, normal);

            // Already separating: the pair was resolved by an earlier contact this step, and
            // a second impulse would suck them back together.
            if (relativeVelocity > 0.0f)
            {
                return;
            }

            // Restitution is 1.0 for every bouncing body in the game, hence the bare 2.
            var impulse = -2.0f * relativeVelocity / inverseMassSum;
            var push = normal * impulse;
            a.Velocity -= push * inverseMassA;
            b.Velocity += push * inverseMassB;
        }

        private static int CellIndex(float value) => (int)MathF.Floor(value / CellSize);

        private static long CellKey(int x, int y) => ((long)x << 32) ^ (uint)y;

        private static long PairKey(int a, int b)
        {
            var low = Math.Min(a, b);
            var high = Math.Max(a, b);
            return ((long)low << 32) | (uint)high;
        }
    }
}

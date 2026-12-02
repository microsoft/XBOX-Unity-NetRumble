// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Game/Gameplay/MatchSession.cs at ff49202 (MIT).
// Ported from Godot NetRumble world.gd.
#nullable enable

using System;
using NetRumble.Core;
using NetRumble.Core.Net;
using NetRumble.Core.Objects;
using NetRumble.Game.Fx;
using NetRumble.Game.Input;
using NetRumble.Game.Rendering;
using UnityEngine;
using CoreVector2 = System.Numerics.Vector2;
using GameObject = UnityEngine.GameObject;

namespace NetRumble.Game.Gameplay
{
    /// <summary>
    /// One running match and everything drawn in it: the simulation, the director that drives
    /// its states, the camera, the renderer, the effects, the reticle and the local input.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Fixed steps.</b> The simulation advances in steps of 1/60 s
    /// (<see cref="MatchTiming.SimulationTicksPerSecond"/>), taken from a sum of frame times. The
    /// input of the frame is read before the steps, so a ship acts on this frame's input, as
    /// Godot read input in <c>_physics_process</c> before the world tick. A frame takes at most
    /// <see cref="MaxStepsPerFrame"/> steps and drops the rest, so a long stall cannot snowball.
    /// The drawing reads the last step; it does not interpolate between steps.
    /// </para>
    /// <para>
    /// The session owns the world, the director and its scene objects. The network, the stage
    /// and the input actions outlive it, so the next match can use them.
    /// </para>
    /// <para>
    /// <b>Lights.</b> After it draws, the session gives the lit body shader the passing lights of
    /// the frame (<see cref="LightField"/>). At the end of the match it turns them off and reports
    /// how many it used.
    /// </para>
    /// </remarks>
    public sealed class MatchSession : IDisposable
    {
        private const int MaxStepsPerFrame = 8;

        private const float StepSeconds = 1.0f / MatchTiming.SimulationTicksPerSecond;

        private readonly MatchStage _stage;
        private readonly GameObject _root;
        private readonly LocalInput _input;
        private readonly MatchCamera _camera;
        private readonly Starfield _starfield;
        private readonly MatchRenderer _renderer;
        private readonly CpuParticles _particles;
        private readonly AimReticle _reticle;
        private readonly ScreenFlash _flash;
        private readonly LightField _lights = new LightField();
        private readonly IRenderEvidence _renderEvidence;
        private readonly IGameplayEffectEvidence _effectEvidence;
        private readonly GameplayEffectRole _effectRole;
        private readonly int[] _effectCounts =
            new int[EffectLibrary.EventTypeCount * GameplayEffectSummary.SourceCount];
        private readonly ShipDestructionObservation[] _pendingShipDestructions =
            new ShipDestructionObservation[MaxStepsPerFrame * NetProtocol.MaxPlayers];
        private int _pendingShipDestructionCount;

        /// <summary>Whether the bodies take the lights: the device runs the lit body shader.</summary>
        private readonly bool _litBodies;

        /// <summary>The local player's colour, which tints every effect, as in Godot.</summary>
        private readonly Color _effectTint;

        private float _accumulator;
        private bool _covered;
        private bool _disposed;

        /// <summary>Builds the world and its views, and starts the director's state machine.</summary>
        /// <param name="controls">
        /// The local player's Match actions. The session only reads them: the code that owns
        /// them turns them on.
        /// </param>
        public MatchSession(MatchSetup setup, MatchStage stage, GameInputActions.MatchActions controls)
        {
            if (setup is null)
            {
                throw new ArgumentNullException(nameof(setup));
            }

            _stage = stage ?? throw new ArgumentNullException(nameof(stage));
            _input = new LocalInput(controls);
            Network = setup.Network;
            World = new World(setup.RandomSeed, setup.Diagnostics, setup.EventDropRule);

            // Before the director starts the world, which sets the first wait for a pickup from it.
            World.PowerUpFrequency = setup.PowerUpFrequency;
            Director = new MatchDirector(setup.Network, setup.GameMode, setup.Diagnostics, setup.FirstMatchCohort);
            Director.Setup(World);
            _effectTint = CoreSpace.ToColor(setup.Network.LocalPlayer?.Color ?? RgbaColor.White);
            _renderEvidence = setup.RenderEvidence;
            _effectEvidence = setup.EffectEvidence;
            _effectRole = Network.IsOffline
                ? GameplayEffectRole.Solo
                : Network.IsHost ? GameplayEffectRole.Host : GameplayEffectRole.Guest;
            _litBodies = stage.Content.LitBodiesSupported;

            _root = new GameObject("NetRumble Match");
            _root.transform.SetParent(stage.Root, false);

            var parent = _root.transform;
            _camera = new MatchCamera(parent);
            _starfield = new Starfield(stage.Content, parent);
            _renderer = new MatchRenderer(stage.Content, parent, World, stage.Random);
            _particles = new CpuParticles(stage.Content, parent, stage.Random);
            _reticle = new AimReticle(stage.Content, parent);
            _flash = new ScreenFlash(stage.Content, parent);

            // The world decides when an effect happens; this layer owns how it looks and sounds.
            World.GameplayEvent += OnGameplayEvent;
            World.LocalShipChanged += OnLocalShipChanged;

            // A client has no local ship until the layout arrives, so the view starts at the
            // world centre, then snaps to the ship in OnLocalShipChanged.
            var start = World.LocalShip?.Position ?? new CoreVector2(World.WorldWidth * 0.5f, World.WorldHeight * 0.5f);
            _camera.SnapTo(start, World.WorldWidth, World.WorldHeight);
        }

        public World World { get; }

        public MatchDirector Director { get; }

        public IMatchNetwork Network { get; }

        /// <summary>
        /// A screen covers the match, such as the game menu or a dialog. Until <see cref="Uncover"/>, the local ship
        /// reads no input, and the system pointer shows instead of the aiming reticle, so the player can point at the
        /// screen. The match itself runs on.
        /// </summary>
        public void Cover()
        {
            _covered = true;
            _input.Hold();
        }

        /// <summary>
        /// The screen over the match closed. The ship reads input again, but a held mine or aim input counts only after
        /// it is let go, so the press that closed the screen does not also act in the match.
        /// </summary>
        public void Uncover()
        {
            _covered = false;
            _input.Release();
        }

        /// <summary>
        /// The pilot that flies the local ship in place of the player's input from the next step on,
        /// or null for the player's input. While a screen covers the match, the ship reads no input, as for the player.
        /// </summary>
        public IShipPilot? Pilot { get; set; }

        /// <summary>Reads the input, runs the due simulation steps, and moves every view.</summary>
        /// <param name="frameSeconds">The time since the last frame.</param>
        /// <param name="clockSeconds">The time since start-up, for the starfield drift.</param>
        public void Update(float frameSeconds, float clockSeconds)
        {
            if (_disposed)
            {
                return;
            }

            _camera.UpdateViewSize();
            _input.Sample();

            // The pointer resolves through the camera of the last frame: the view the player saw. A screen over the
            // match takes the pointer, so the reticle hides and the system pointer shows.
            var cursor = !_covered && _input.Pointer is { } pointer
                ? _camera.ScreenToCore(pointer)
                : (CoreVector2?)null;

            // Holding the left mouse button is the aim gesture, as in Godot.
            var aiming = _input.AimHeld && cursor.HasValue;
            _reticle.Update(cursor, _input.MouseIsActiveDevice, aiming, frameSeconds);

            _accumulator += frameSeconds;
            var steps = 0;

            while (_accumulator >= StepSeconds && steps < MaxStepsPerFrame)
            {
                World.SetLocalInput(_input.Movement, _input.Fire, _input.DeployMineHeld, aiming ? cursor : null);

                if (!_covered)
                {
                    Pilot?.Step(StepSeconds);
                }

                _input.OnStepConsumed();
                Director.Tick(StepSeconds);
                _renderer.RecordStep(World);
                RocketTrails.EmitStep(World, _particles);
                _accumulator -= StepSeconds;
                steps++;
            }

            if (steps == MaxStepsPerFrame && _accumulator >= StepSeconds)
            {
                _accumulator = 0.0f;
            }

            var target = World.LocalShip is { IsActive: true } ship ? ship.Position : (CoreVector2?)null;
            _camera.Update(target, World.WorldWidth, World.WorldHeight, frameSeconds);
            ReportPendingShipDestructions();

            // Positional sounds are heard from the view centre, as in Godot and MonoGame.
            _stage.Sounds.SetListener(_camera.Position);

            _particles.Update(frameSeconds);
            _starfield.Update(clockSeconds);
            _starfield.Draw(_camera.View);
            _flash.Update(frameSeconds, _camera.View);
            _renderer.Draw(World, frameSeconds);
            _particles.Draw();
            _reticle.Draw();

            // The lit bodies take the lights of this frame, the nearest to the view centre first.
            _lights.Update(frameSeconds);
            _lights.Publish(World, _camera.Position);
        }

        /// <summary>Tears the match down, as Godot frees the world scene.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            World.GameplayEvent -= OnGameplayEvent;
            World.LocalShipChanged -= OnLocalShipChanged;

            // The match plays no more sounds, so the counts of its sounds go to the evidence of the run.
            _effectEvidence.MatchEnded(new GameplayEffectSummary(
                _effectRole,
                _effectCounts,
                World.ShipDestroyedFactsSent,
                World.ShipDestroyedFactsReceived,
                World.ReceivedGameplayEventMessages,
                World.DroppedGameplayEventMessages));
            _stage.ReportSoundCounts();

            // No light outlives the match. Its light counts go to the evidence of the run.
            _lights.ReportCounts(_renderEvidence, _litBodies);
            _lights.Dispose();
            Director.Dispose();

            // The reticle gives the system pointer back.
            _reticle.Dispose();
            _flash.Dispose();
            _particles.Dispose();
            _renderer.Dispose();
            _starfield.Dispose();
            _camera.Dispose();

            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
            }
        }

        private void OnGameplayEvent(GameplayEventType eventType, CoreVector2 position, GameplayEventSource source)
        {
            var effect = EffectLibrary.EffectFor(eventType);

            if (effect != null)
            {
                _particles.Spawn(effect, position, _effectTint);
            }

            _stage.Sounds.PlayEvent(eventType, position);
            _flash.OnGameplayEvent(eventType, position, World.LocalShip?.Position);
            _lights.OnGameplayEvent(eventType, position);

            if (EffectLibrary.HasPresentation(eventType))
            {
                var index = ((int)eventType * GameplayEffectSummary.SourceCount) + (int)source;
                _effectCounts[index]++;
            }

            if (eventType == GameplayEventType.ShipDestroyed)
            {
                if (_pendingShipDestructionCount < _pendingShipDestructions.Length)
                {
                    _pendingShipDestructions[_pendingShipDestructionCount++] =
                        new ShipDestructionObservation(position, source);
                }
                else
                {
                    ReportShipDestruction(position, source);
                }
            }
        }

        private void ReportPendingShipDestructions()
        {
            for (var i = 0; i < _pendingShipDestructionCount; i++)
            {
                var observation = _pendingShipDestructions[i];
                ReportShipDestruction(observation.Position, observation.Source);
            }

            _pendingShipDestructionCount = 0;
        }

        private void ReportShipDestruction(CoreVector2 position, GameplayEventSource source)
        {
            var viewport = _camera.WorldToViewportPoint(position);
            var inView = viewport.z > 0.0f
                && viewport.x >= 0.0f && viewport.x <= 1.0f
                && viewport.y >= 0.0f && viewport.y <= 1.0f;
            var screenPosition = inView
                ? new GameplayEffectViewportPosition(
                    Mathf.RoundToInt(Mathf.Clamp01(viewport.x) * 100.0f),
                    Mathf.RoundToInt(Mathf.Clamp01(viewport.y) * 100.0f))
                : default;
            _effectEvidence.ShipDestructionPlayed(_effectRole, source, screenPosition);
        }

        private readonly struct ShipDestructionObservation
        {
            public ShipDestructionObservation(CoreVector2 position, GameplayEventSource source)
            {
                Position = position;
                Source = source;
            }

            public CoreVector2 Position { get; }

            public GameplayEventSource Source { get; }
        }

        /// <summary>Snaps the view to a respawned ship, so it does not sweep across the map, as in Godot.</summary>
        private void OnLocalShipChanged(Ship? ship)
        {
            if (ship != null)
            {
                _camera.SnapTo(ship.Position, World.WorldWidth, World.WorldHeight);
            }
        }
    }
}

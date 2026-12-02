// The player's settings: Godot NetRumble's values and ranges, binding overrides, and MonoGame NetRumble's caption mode.
// Ported from Godot NetRumble player_profile.gd and MonoGame
// NetRumble PlayerProfile.cs.
#nullable enable

using System;
using NetRumble.Core;
using NetRumble.Core.Tuning;
using NetRumble.Game.Content;
using NetRumble.Platform.Networking;

namespace NetRumble.Game.Profile
{
    /// <summary>
    /// The player's settings: the levels of the sound, the window, the choices of the
    /// Practice lobby, the power-up frequency, whether the roster shows over a match,
    /// the overrides of the control bindings, and the captions of voice chat.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The values, their defaults and their ranges are Godot NetRumble's, and each change keeps a value in its range.
    /// The overrides of the control bindings are a Unity addition: Godot NetRumble has no remapping.
    /// The caption mode is MonoGame NetRumble's, with its default: Godot NetRumble has no captions.
    /// </para>
    /// <para>
    /// A change raises <see cref="Changed"/> at once, so the game applies it live, and the settings remember that they
    /// changed since the last save. They never write a save themselves: <see cref="SettingsStore"/> does.
    /// </para>
    /// <para>Use the settings on the main thread only.</para>
    /// </remarks>
    public sealed class PlayerSettings
    {
        private float _masterVolume = ProfileDefaults.DefaultMasterVolume;
        private float _musicVolume = ProfileDefaults.DefaultMusicVolume;
        private float _effectsVolume = ProfileDefaults.DefaultEffectsVolume;
        private float _voiceChatVolume = ProfileDefaults.DefaultVoiceChatVolume;
        private int _shipStyle = ProfileDefaults.DefaultShipStyle;
        private int _shipColour = ProfileDefaults.DefaultShipColour;
        private bool _fullscreen = ProfileDefaults.DefaultFullscreen;
        private bool _showRosterOverlay = ProfileDefaults.DefaultShowRosterOverlay;
        private int _practiceOpponents = ProfileDefaults.DefaultPracticeBots;
        private float _powerUpFrequency = ProfileDefaults.DefaultPowerUpFrequency;
        private string _controlBindings = string.Empty;
        private CaptionMode _captionMode = ProfileDefaults.DefaultCaptionMode;

        /// <summary>A value changed. The game applies the settings again.</summary>
        public event Action? Changed;

        /// <summary>The master volume, from 0 to 1.</summary>
        public float MasterVolume => _masterVolume;

        /// <summary>The music volume under the master volume, from 0 to 1.</summary>
        public float MusicVolume => _musicVolume;

        /// <summary>The volume of the sound effects under the master volume, from 0 to 1.</summary>
        public float EffectsVolume => _effectsVolume;

        /// <summary>
        /// The volume of the voice chat, from 0 to 1. The game keeps it for the voice chat of an online match.
        /// </summary>
        public float VoiceChatVolume => _voiceChatVolume;

        /// <summary>The ship style of the local player, from 0 to the last style.</summary>
        public int ShipStyle => _shipStyle;

        /// <summary>The ship colour of the local player, as an index into the palette.</summary>
        public int ShipColour => _shipColour;

        /// <summary>True when the game plays in full screen, false when it plays in a window.</summary>
        public bool Fullscreen => _fullscreen;

        /// <summary>True when the roster of the players shows over a match.</summary>
        public bool ShowRosterOverlay => _showRosterOverlay;

        /// <summary>The number of bots of the Practice lobby, from none to the most that Practice takes.</summary>
        public int PracticeOpponents => _practiceOpponents;

        /// <summary>
        /// The power-up frequency, from 0 to 1: the higher it is,
        /// the sooner a pickup drops, and the more lie in the arena.
        /// </summary>
        public float PowerUpFrequency => _powerUpFrequency;

        /// <summary>
        /// The overrides of the control bindings, in the Input System's own format. Empty when no control is changed.
        /// </summary>
        public string ControlBindings => _controlBindings;

        /// <summary>Whether the game asks for captions of the other players' voices in an online match.</summary>
        public CaptionMode CaptionMode => _captionMode;

        /// <summary>True when a value changed since the settings were loaded or saved.</summary>
        public bool HasUnsavedChanges { get; private set; }

        /// <summary>Sets the master volume, kept from 0 to 1.</summary>
        public void SetMasterVolume(float volume) => Set(ref _masterVolume, Level(volume));

        /// <summary>Sets the music volume, kept from 0 to 1.</summary>
        public void SetMusicVolume(float volume) => Set(ref _musicVolume, Level(volume));

        /// <summary>Sets the volume of the sound effects, kept from 0 to 1.</summary>
        public void SetEffectsVolume(float volume) => Set(ref _effectsVolume, Level(volume));

        /// <summary>Sets the volume of the voice chat, kept from 0 to 1.</summary>
        public void SetVoiceChatVolume(float volume) => Set(ref _voiceChatVolume, Level(volume));

        /// <summary>Sets the ship style, kept from 0 to the last style.</summary>
        public void SetShipStyle(int style)
            => Set(ref _shipStyle, Math.Clamp(style, 0, GameContent.ShipStyleCount - 1));

        /// <summary>Sets the ship colour, kept in the palette.</summary>
        public void SetShipColour(int colour)
            => Set(ref _shipColour, Math.Clamp(colour, 0, TuningLibrary.Palette.Size - 1));

        /// <summary>Sets full screen, or a window.</summary>
        public void SetFullscreen(bool fullscreen) => Set(ref _fullscreen, fullscreen);

        /// <summary>Sets whether the roster shows over a match.</summary>
        public void SetShowRosterOverlay(bool show) => Set(ref _showRosterOverlay, show);

        /// <summary>
        /// Sets the number of bots of the Practice lobby, kept from none to the most that Practice takes.
        /// </summary>
        public void SetPracticeOpponents(int count)
            => Set(ref _practiceOpponents, Math.Clamp(count, 0, MatchPeers.MaxPracticeBots));

        /// <summary>Sets the power-up frequency, kept from 0 to 1.</summary>
        public void SetPowerUpFrequency(float frequency) => Set(ref _powerUpFrequency, Level(frequency));

        /// <summary>
        /// Sets the overrides of the control bindings, in the Input System's own format. Null or empty means no change.
        /// </summary>
        public void SetControlBindings(string? bindings) => Set(ref _controlBindings, bindings ?? string.Empty);

        /// <summary>Sets the caption mode. A value that names no mode becomes the default mode.</summary>
        public void SetCaptionMode(CaptionMode mode)
        {
            var kept = (mode is CaptionMode.PlatformSetting or CaptionMode.On or CaptionMode.Off)
                ? mode
                : ProfileDefaults.DefaultCaptionMode;

            // An enum is not IEquatable<T>, so the mode is compared here, not in Set.
            if (_captionMode != kept)
            {
                _captionMode = kept;
                MarkChanged();
            }
        }

        /// <summary>
        /// Takes every value of <paramref name="other"/> with one <see cref="Changed"/>,
        /// as the values of a save that has just loaded: the settings then have no unsaved change.
        /// </summary>
        internal void TakeSaved(PlayerSettings other)
        {
            if (other is null)
            {
                throw new ArgumentNullException(nameof(other));
            }

            _masterVolume = other._masterVolume;
            _musicVolume = other._musicVolume;
            _effectsVolume = other._effectsVolume;
            _voiceChatVolume = other._voiceChatVolume;
            _shipStyle = other._shipStyle;
            _shipColour = other._shipColour;
            _fullscreen = other._fullscreen;
            _showRosterOverlay = other._showRosterOverlay;
            _practiceOpponents = other._practiceOpponents;
            _powerUpFrequency = other._powerUpFrequency;
            _controlBindings = other._controlBindings;
            _captionMode = other._captionMode;
            HasUnsavedChanges = false;
            Changed?.Invoke();
        }

        /// <summary>The values that the settings hold now have been saved.</summary>
        internal void MarkSaved() => HasUnsavedChanges = false;

        private static float Level(float value) => float.IsNaN(value) ? 0f : Math.Clamp(value, 0f, 1f);

        private void Set<T>(ref T field, T value)
            where T : IEquatable<T>
        {
            if (field.Equals(value))
            {
                return;
            }

            field = value;
            MarkChanged();
        }

        // A value changed since the settings were loaded or saved, and the game applies the settings again.
        private void MarkChanged()
        {
            HasUnsavedChanges = true;
            Changed?.Invoke();
        }
    }
}

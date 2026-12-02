// What the options of both menus change: the signed-in player's settings, their save, and the bindings of the controls.
// Ported from Godot NetRumble nr_options_rows.gd.
#nullable enable

using System;
using NetRumble.Game.Input;
using NetRumble.Game.Profile;
using NetRumble.Platform.Networking;
using UnityEngine.InputSystem;

namespace NetRumble.Screens.Options
{
    /// <summary>
    /// What the options of the main menu and of the game menu change:
    /// the signed-in player's settings, their save, and the bindings of the controls.
    /// It also tells whether the captions of the voice chat are available, for the note under their setting.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The start-up makes it once. The settings apply live, through the start-up, and the options save them when the
    /// player leaves their rows, as Godot NetRumble does. The play flow saves the choices of the lobby the same way.
    /// </para>
    /// <para>
    /// A write that fails reaches the game's one notice "Could Not Save" through the store of the settings. The changes
    /// stay in the game, so the next save, or the commit at a suspend, at a sign-out or at the quit, writes them.
    /// </para>
    /// </remarks>
    public sealed class PlayerOptions
    {
        private readonly SettingsStore _store;
        private readonly GameInputActions.MenuActions _menu;
        private readonly ICaptionSource _captions;

        /// <param name="store">The signed-in player's settings and their save.</param>
        /// <param name="captions">The captions of the voice chat, which tell whether captions are available.</param>
        public PlayerOptions(SettingsStore store, GameInputActions input, ICaptionSource captions)
        {
            if (store is null)
            {
                throw new ArgumentNullException(nameof(store));
            }

            if (input is null)
            {
                throw new ArgumentNullException(nameof(input));
            }

            if (captions is null)
            {
                throw new ArgumentNullException(nameof(captions));
            }

            _store = store;
            _captions = captions;
            Remapping = input.Remapping;
            _menu = input.Menu;
            OptionsKey = input.Options;
        }

        internal GameInputActions.MenuActions Menu => _menu;

        internal InputAction OptionsKey { get; }

        /// <summary>The settings, which the rows show and change.</summary>
        internal PlayerSettings Settings => _store.Settings;

        /// <summary>True when the player's saves are ready, so the settings can change and be saved.</summary>
        internal bool CanChange => _store.CanSave;

        /// <summary>True when the chat service of this session can give captions of the voice chat.</summary>
        internal bool CaptionsAvailable => _captions.IsAvailable;

        /// <summary>The controls that the player can change.</summary>
        internal ControlRemapping Remapping { get; }

        /// <summary>
        /// The device whose Submit pressed in this frame:
        /// a gamepad, or else the keyboard and the mouse, as for a click.
        /// </summary>
        internal ControlDevice SubmitDevice()
        {
            var submit = _menu.Submit;
            return submit.WasPressedThisFrame() && submit.activeControl?.device is Gamepad
                ? ControlDevice.Gamepad
                : ControlDevice.KeyboardMouse;
        }

        /// <summary>Keeps the bindings of the controls as they are now in the settings, after a new binding.</summary>
        internal void KeepControls() => Settings.SetControlBindings(Remapping.SaveOverrides());

        /// <summary>Gives every control its default binding again, and keeps that in the settings.</summary>
        internal void ResetControls()
        {
            Remapping.ResetToDefaults();
            KeepControls();
        }

        /// <summary>Writes the settings when they changed since the last save.</summary>
        internal void Save()
        {
            if (Settings.HasUnsavedChanges)
            {
                _store.Save();
            }
        }
    }
}

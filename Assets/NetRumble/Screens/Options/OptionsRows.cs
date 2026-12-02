// The rows of the options for the main menu and the game menu: Godot's settings, MonoGame's captions, and the controls.
// Ported from Godot NetRumble nr_options_rows.gd and nr_menu_list.gd, and from MonoGame
// NetRumble OptionsScreen.cs and GameMenuScreen.cs.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core;
using NetRumble.Game.Input;
using NetRumble.Game.Profile;
using NetRumble.Platform;
using NetRumble.Platform.Networking;
using NetRumble.Screens.Focus;
using NetRumble.Text;

namespace NetRumble.Screens.Options
{
    /// <summary>The rows of the options: one set for the main menu and for the game menu.</summary>
    /// <remarks>
    /// <para>
    /// The rows go into the menu list of the screen that opens them, and that screen adds its own Back after them,
    /// as in Godot. Each row changes the settings at once, and the start-up applies the change live.
    /// The screen saves the settings when the player leaves the rows.
    /// </para>
    /// <para>
    /// The rows are Godot's: Graphics, Audio and Gameplay. A console build has no Graphics section,
    /// as MonoGame NetRumble's console build has none. A switch goes round past its ends. The volumes and the
    /// power-up frequency use sliders that stop at their ends. The Accessibility section is MonoGame NetRumble's:
    /// the captions of the voice chat in a match, with MonoGame's three values of its game menu, Platform Default,
    /// On and Off, which go round past either end. When this session's chat service cannot give captions, a note under
    /// the row says so, and the row still keeps the player's choice. The rows of the controls are a Unity addition,
    /// and they show on their own screen (<see cref="ControlsScreen"/>), as MonoGame NetRumble's controls do:
    /// each row shows a control's binding on the keyboard and the mouse, and on a gamepad. Submit on a row starts a new
    /// binding for the device that pressed it; a click starts one for the keyboard and the mouse. A control without
    /// a binding on that device takes the other device. The last row gives every control its default binding again.
    /// </para>
    /// <para>While the player's saves are not ready, the rows are a note that says to sign in, as in Godot.</para>
    /// </remarks>
    internal sealed class OptionsRows
    {
        private const int MaxPercent = LevelPercent.Max;
        private const int VolumeStepPercent = 5;
        private const int VolumeSteps = MaxPercent / VolumeStepPercent;

        /// <summary>The steps of the power-up frequency from 0 to 1: Godot's step of 0.05.</summary>
        private const int FrequencySteps = 20;

        /// <summary>The last caption mode in the order of the row: Platform Default, On, Off.</summary>
        private const int LastCaptionMode = (int)CaptionMode.Off;

        private readonly Screen _owner;
        private readonly PlayerOptions _options;
        private readonly Action<Screen> _push;
        private readonly List<(RemappableControl Control, ValueRow Row)> _controlRows =
            new List<(RemappableControl, ValueRow)>();

        private OptionsRows(Screen owner, PlayerOptions options, Action<Screen> push)
        {
            _owner = owner;
            _options = options;
            _push = push;
        }

        private PlayerSettings Settings => _options.Settings;

        private ScreenText Text => _owner.Text;

        /// <summary>
        /// Adds the rows of the settings to <paramref name="list"/> of <paramref name="owner"/>. Add Back after them.
        /// </summary>
        public static void Add(MenuList list, Screen owner, PlayerOptions options)
            => Create(list, owner, options, _ => { }).Build(list);

        /// <summary>
        /// Adds the rows of the controls, with the row that gives every control its default binding again, to
        /// <paramref name="list"/> of <paramref name="owner"/>. Add Back after them.
        /// </summary>
        /// <param name="push">Opens a screen over the owner: the popup of a new binding.</param>
        public static void AddControls(MenuList list, Screen owner, PlayerOptions options, Action<Screen> push)
            => Create(list, owner, options, push ?? throw new ArgumentNullException(nameof(push))).BuildControls(list);

        private static OptionsRows Create(MenuList list, Screen owner, PlayerOptions options, Action<Screen> push)
        {
            if (list is null)
            {
                throw new ArgumentNullException(nameof(list));
            }

            return new OptionsRows(
                owner ?? throw new ArgumentNullException(nameof(owner)),
                options ?? throw new ArgumentNullException(nameof(options)),
                push);
        }

        // A value outside the enumeration is not a control. A missing name still shows as CS8509.
#pragma warning disable CS8524
        /// <summary>The name of <paramref name="control"/> in the string table.</summary>
        internal static TextId NameOf(RemappableControl control) => control switch
        {
            RemappableControl.MoveUp => TextId.ControlMoveUp,
            RemappableControl.MoveDown => TextId.ControlMoveDown,
            RemappableControl.MoveLeft => TextId.ControlMoveLeft,
            RemappableControl.MoveRight => TextId.ControlMoveRight,
            RemappableControl.FireUp => TextId.ControlFireUp,
            RemappableControl.FireDown => TextId.ControlFireDown,
            RemappableControl.FireLeft => TextId.ControlFireLeft,
            RemappableControl.FireRight => TextId.ControlFireRight,
            RemappableControl.DeployMine => TextId.ControlDeployMine,
            RemappableControl.GameMenu => TextId.ControlGameMenu,
            RemappableControl.VoiceChat => TextId.ControlVoiceChat,
            RemappableControl.AimAtPointer => TextId.ControlAimAtPointer,
            RemappableControl.ToggleReady => TextId.ControlToggleReady,
        };
#pragma warning restore CS8524

        /// <summary>The whole percent of a level from 0 to 1, rounded as Godot's <c>roundi</c> rounds.</summary>
        private static int PercentOf(float level) => LevelPercent.Of(level);

        private static float NearestGridValue(float fraction, int steps)
            => Math.Clamp(RoundHalfAway(fraction * steps), 0, steps) / (float)steps;

        private static float NextGridValue(float value, int direction, int steps)
        {
            var current = (int)(value * steps);
            var grid = current / (float)steps;
            var next = direction > 0
                ? (value < grid ? current : current + 1)
                : (value > grid ? current : current - 1);
            return Math.Clamp(next, 0, steps) / (float)steps;
        }

        private static int RoundHalfAway(float value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

        /// <summary>
        /// The value after a step of <paramref name="direction"/> that
        /// goes round past either end of 0 to <paramref name="last"/>.
        /// </summary>
        private static int StepRound(int value, int direction, int last)
        {
            var count = last + 1;
            return (((value + direction) % count) + count) % count;
        }

        private void Build(MenuList list)
        {
            if (!_options.CanChange)
            {
                list.AddNote(Text.Words(TextId.OptionsNeedSignIn), TextStyles.Body);
                return;
            }

            // A console game fills the screen, so a console has no Graphics section,
            // as in MonoGame NetRumble's console build.
            if (!DevicePlatform.IsConsole)
            {
                list.AddHeader(Text.Words(TextId.OptionsGraphics));
                AddSwitch(list, TextId.OptionsFullscreen, () => Settings.Fullscreen, Settings.SetFullscreen);
            }

            list.AddHeader(Text.Words(TextId.OptionsAudio));
            AddVolume(list, TextId.OptionsMasterVolume, () => Settings.MasterVolume, Settings.SetMasterVolume);
            AddVolume(list, TextId.OptionsMusicVolume, () => Settings.MusicVolume, Settings.SetMusicVolume);
            AddVolume(list, TextId.OptionsEffectsVolume, () => Settings.EffectsVolume, Settings.SetEffectsVolume);
            AddVolume(list, TextId.OptionsVoiceChatVolume, () => Settings.VoiceChatVolume, Settings.SetVoiceChatVolume);

            list.AddHeader(Text.Words(TextId.OptionsGameplay));
            AddPowerUpFrequency(list);
            AddSwitch(
                list,
                TextId.OptionsShowRosterOverlay,
                () => Settings.ShowRosterOverlay,
                Settings.SetShowRosterOverlay);

            list.AddHeader(Text.Words(TextId.OptionsAccessibility));
            AddCaptionMode(list);
        }

        private void BuildControls(MenuList list)
        {
            if (!_options.CanChange)
            {
                list.AddNote(Text.Words(TextId.OptionsNeedSignIn), TextStyles.Body);
                return;
            }

            foreach (var control in _options.Remapping.Controls)
            {
                var row = list.AddValue(NameOf(control), step: null, pressed: () => StartRebind(control));
                _controlRows.Add((control, row));
            }

            list.AddButton(TextId.ControlsReset, ResetControls);
            ShowControls();
        }

        /// <summary>A setting that is off or on. Left and right switch it.</summary>
        private void AddSwitch(MenuList list, TextId name, Func<bool> read, Action<bool> write)
        {
            ValueRow? row = null;
            row = list.AddValue(name, step: _ =>
            {
                write(!read());
                Show(row!, read());
            }, pressed: null);
            Show(row, read());
        }

        private void AddVolume(MenuList list, TextId name, Func<float> read, Action<float> write)
        {
            ValueRow? row = null;
            row = list.AddSlider(name,
                direction => SetVolume(NextGridValue(read(), direction, VolumeSteps)),
                fraction => SetVolume(NearestGridValue(fraction, VolumeSteps)));
            ShowVolume(read());

            void SetVolume(float volume)
            {
                if (volume != read())
                {
                    write(volume);
                    ShowVolume(read());
                }
            }

            void ShowVolume(float volume)
            {
                ShowPercent(row!, PercentOf(volume));
                row!.ShowFraction(volume);
            }
        }

        /// <summary>
        /// The power-up frequency from 0 to 1, in steps of 0.05,
        /// which stops at its ends. It shows the time between two drops.
        /// </summary>
        private void AddPowerUpFrequency(MenuList list)
        {
            ValueRow? row = null;
            row = list.AddSlider(TextId.OptionsPowerUpFrequency,
                direction => SetFrequency(NextGridValue(Settings.PowerUpFrequency, direction, FrequencySteps)),
                fraction => SetFrequency(NearestGridValue(fraction, FrequencySteps)));
            ShowFrequency(row);

            void SetFrequency(float frequency)
            {
                if (frequency != Settings.PowerUpFrequency)
                {
                    Settings.SetPowerUpFrequency(frequency);
                    ShowFrequency(row!);
                }
            }
        }

        /// <summary>
        /// The captions of the voice chat: Platform Default, On or Off, which go round past either end.
        /// A note under the row says when this session's chat service cannot give captions.
        /// </summary>
        private void AddCaptionMode(MenuList list)
        {
            ValueRow? row = null;
            row = list.AddValue(TextId.OptionsVoiceChatTranscription, step: direction =>
            {
                Settings.SetCaptionMode((CaptionMode)StepRound((int)Settings.CaptionMode, direction, LastCaptionMode));
                ShowCaptionMode(row!);
            }, pressed: null);
            ShowCaptionMode(row);

            if (!_options.CaptionsAvailable)
            {
                list.AddNote(Text.Words(TextId.CaptionsUnavailable), TextStyles.Body);
            }
        }

        private void Show(ValueRow row, bool on) => row.ShowValue(Text.Words(on ? TextId.OptionOn : TextId.OptionOff));

        private void ShowCaptionMode(ValueRow row) => row.ShowValue(Text.Words(Settings.CaptionMode switch
        {
            CaptionMode.On => TextId.OptionOn,
            CaptionMode.Off => TextId.OptionOff,
            _ => TextId.OptionPlatformDefault,
        }));

        private void ShowPercent(ValueRow row, int percent)
            => row.ShowValue(Text.Words(TextId.OptionPercent, TextArgument.Number("percent", percent)));

        /// <summary>
        /// Shows the time between two drops, which means more to a
        /// player than the value itself, and the value on the bar.
        /// </summary>
        private void ShowFrequency(ValueRow row)
        {
            var frequency = Settings.PowerUpFrequency;
            var seconds = RoundHalfAway(PickupRules.PowerUpSpawnIntervalSeconds(frequency));
            row.ShowValue(Text.Words(TextId.OptionPowerUpInterval, TextArgument.Number("seconds", seconds)));
            row.ShowFraction(frequency);
        }

        /// <summary>Starts a new binding of <paramref name="control"/> for the device that pressed the row.</summary>
        private void StartRebind(RemappableControl control)
        {
            var remapping = _options.Remapping;
            var device = _options.SubmitDevice();

            if (!remapping.HasBinding(control, device))
            {
                device = device == ControlDevice.Gamepad ? ControlDevice.KeyboardMouse : ControlDevice.Gamepad;
            }

            if (remapping.HasBinding(control, device))
            {
                _push(new RebindScreen(_options, control, device, ShowControls));
            }
        }

        private void ResetControls()
        {
            _options.ResetControls();
            ShowControls();
        }

        /// <summary>Shows the binding of each control on both devices.</summary>
        private void ShowControls()
        {
            var remapping = _options.Remapping;

            foreach (var (control, row) in _controlRows)
            {
                row.ShowValue(Text.Words(
                    TextId.ControlBindingPair,
                    TextArgument.Text(
                        "keyboard",
                        BindingWords(remapping.BindingName(control, ControlDevice.KeyboardMouse))),
                    TextArgument.Text("gamepad", BindingWords(remapping.BindingName(control, ControlDevice.Gamepad)))));
            }
        }

        /// <summary>
        /// The name of a bound control, or the dash of the string table for a control without a binding there.
        /// </summary>
        private string BindingWords(string bindingName)
            => string.IsNullOrEmpty(bindingName) ? Text.Words(TextId.ControlNoBinding) : bindingName;
    }
}

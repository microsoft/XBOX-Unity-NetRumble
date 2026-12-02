// The controls a player can change: bindings per device, a new binding from a press, the reset, and saved overrides.
#nullable enable

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;

namespace NetRumble.Game.Input
{
    /// <summary>
    /// A control that the player can change: one Match action or one direction of it, or the lobby's Ready.
    /// </summary>
    /// <remarks>Zero is not a control, so an unset value never reads as one.</remarks>
    public enum RemappableControl : byte
    {
        MoveUp = 1,
        MoveDown,
        MoveLeft,
        MoveRight,
        FireUp,
        FireDown,
        FireLeft,
        FireRight,
        DeployMine,
        GameMenu,
        VoiceChat,
        AimAtPointer,
        ToggleReady,
    }

    /// <summary>The device of a binding: the keyboard with the mouse, or a gamepad.</summary>
    /// <remarks>Zero is not a device, so an unset value never reads as one.</remarks>
    public enum ControlDevice : byte
    {
        KeyboardMouse = 1,
        Gamepad,
    }

    /// <summary>
    /// The remapping of the game's input actions: the controls that a player can change,
    /// their bindings on each device, a new binding from the next press,
    /// the reset to the defaults, and the overrides as text for the player's settings.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every Match action can change, each direction of Move and Fire on its own, and so can the lobby's Ready.
    /// Submit, Back and the other Menu actions stay as they are, so a player can always reach the menus again.
    /// A control has one binding for each device; the aim at the pointer has only the mouse.
    /// </para>
    /// <para>
    /// A change keeps the default binding and adds an override, so the reset only removes the overrides. Two controls
    /// of the same map and device may not share a control: such a new binding is refused, and the old one stays.
    /// </para>
    /// <para>
    /// The lobby's key of the microphone (Menu/ToggleMicrophone) follows the chat key of a match (Voice Chat),
    /// as Godot's one action <c>open_voice_chat</c> serves both. Both have the same default binding.
    /// A new binding of Voice Chat and a load of the overrides give the lobby's key the override
    /// of Voice Chat on each device, and the reset removes both. So Voice Chat counts as a control
    /// of the Menu map too: it may not take the key of Ready, and Ready may not take its key.
    /// </para>
    /// </remarks>
    public sealed class ControlRemapping
    {
        private static readonly ControlDevice[] Devices = { ControlDevice.KeyboardMouse, ControlDevice.Gamepad };

        private readonly InputActionAsset _asset;
        private readonly InputAction _options;
        private readonly Dictionary<RemappableControl, Target> _targets = new Dictionary<RemappableControl, Target>();
        private readonly List<RemappableControl> _controls = new List<RemappableControl>();

        // The action that follows the binding of a control, on the same devices.
        private readonly Dictionary<RemappableControl, Target> _links = new Dictionary<RemappableControl, Target>();

        internal ControlRemapping(
            InputActionAsset asset,
            GameInputActions.MenuActions menu,
            GameInputActions.MatchActions match,
            InputAction options)
        {
            _asset = asset;
            _options = options;
            Add(RemappableControl.MoveUp, match.Move, "up");
            Add(RemappableControl.MoveDown, match.Move, "down");
            Add(RemappableControl.MoveLeft, match.Move, "left");
            Add(RemappableControl.MoveRight, match.Move, "right");
            Add(RemappableControl.FireUp, match.Fire, "up");
            Add(RemappableControl.FireDown, match.Fire, "down");
            Add(RemappableControl.FireLeft, match.Fire, "left");
            Add(RemappableControl.FireRight, match.Fire, "right");
            Add(RemappableControl.DeployMine, match.DeployMine);
            Add(RemappableControl.GameMenu, match.GameMenu);
            Add(RemappableControl.VoiceChat, match.VoiceChat);
            Add(RemappableControl.AimAtPointer, match.AimAtPointer);
            Add(RemappableControl.ToggleReady, menu.ToggleReady);
            Link(RemappableControl.VoiceChat, menu.ToggleMicrophone);
        }

        /// <summary>The controls that the player can change, in the order of the options.</summary>
        public IReadOnlyList<RemappableControl> Controls => _controls;

        /// <summary>True when <paramref name="control"/> has a binding on <paramref name="device"/>.</summary>
        public bool HasBinding(RemappableControl control, ControlDevice device)
            => TargetOf(control).IndexOn(device) >= 0;

        /// <summary>
        /// The name of the control that <paramref name="control"/> is bound to on <paramref name="device"/>,
        /// such as "W" or "Menu button", or an empty text when it has no binding there.
        /// It follows a change. A gamepad's control has the name that the connected gamepad gives it,
        /// or the XBOX controller's name when no gamepad is connected, in the form of the XBOX Terminology List.
        /// </summary>
        public string BindingName(RemappableControl control, ControlDevice device)
        {
            var target = TargetOf(control);
            var index = target.IndexOn(device);
            return index < 0 ? string.Empty : ControlNames.Of(target.Action, index);
        }

        /// <summary>
        /// Starts a new binding of <paramref name="control"/> on <paramref name="device"/> from the player's next
        /// press. Escape, or B on a gamepad, cancels it. Dispose of the rebind when it has ended, or to cancel it.
        /// </summary>
        /// <exception cref="InvalidOperationException">The control has no binding on that device.</exception>
        public ControlRebind Rebind(RemappableControl control, ControlDevice device)
        {
            var target = TargetOf(control);
            var index = target.IndexOn(device);

            if (index < 0)
            {
                throw new InvalidOperationException("That control has no binding on that device.");
            }

            return new ControlRebind(this, control, device, target.Action, index);
        }

        /// <summary>Removes every change, so each control has its default binding again.</summary>
        public void ResetToDefaults() => _asset.RemoveAllBindingOverrides();

        /// <summary>
        /// The changes of the bindings, as the Input System's JSON. Empty when no control is changed.
        /// </summary>
        public string SaveOverrides() => _asset.SaveBindingOverridesAsJson();

        /// <summary>
        /// Takes the changes of <paramref name="overrides"/>, in place of the changes that
        /// the controls have now. Empty text gives every control its default binding.
        /// </summary>
        /// <returns>
        /// False when the text is invalid or overrides the fixed Options controls:
        /// then every control has its default binding.
        /// </returns>
        public bool LoadOverrides(string overrides)
        {
            var candidate = ScriptableObject.CreateInstance<InputActionAsset>();

            try
            {
                var json = overrides ?? string.Empty;
                candidate.LoadFromJson(_asset.ToJson());
                candidate.LoadBindingOverridesFromJson(json, removeExisting: true);

                if (!OverridesAllowed(candidate))
                {
                    ResetToDefaults();
                    return false;
                }

                _asset.LoadBindingOverridesFromJson(json, removeExisting: true);
                FollowLinks();
                return true;
            }
            catch (ArgumentException)
            {
                ResetToDefaults();
                return false;
            }
            finally
            {
                UnityEngine.Object.Destroy(candidate);
            }
        }

        internal bool IsOptionsControl(string? path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            var layout = InputControlPath.TryGetDeviceLayout(path);

            if (string.IsNullOrEmpty(layout))
            {
                return false;
            }

            using var parts = InputControlPath.Parse(path).GetEnumerator();
            parts.MoveNext();

            if (!parts.MoveNext())
            {
                return false;
            }

            var name = parts.Current.name;

            if (parts.MoveNext())
            {
                return false;
            }

            foreach (var binding in _options.bindings)
            {
                using var reserved = InputControlPath.Parse(binding.path).GetEnumerator();
                reserved.MoveNext();
                var reservedLayout = reserved.Current.layout;
                reserved.MoveNext();

                if (!InputSystem.IsFirstLayoutBasedOnSecond(layout, reservedLayout))
                {
                    continue;
                }

                var reservedName = reserved.Current.name;

                if (string.Equals(name, reservedName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                var control = InputSystem.LoadLayout(layout)?.FindControl(new InternedString(reservedName));

                if (control is { } reservedControl)
                {
                    foreach (var alias in reservedControl.aliases)
                    {
                        if (string.Equals(name, alias.ToString(), StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// The other control that uses <paramref name="path"/> on <paramref name="device"/>, in a map where
        /// <paramref name="control"/> or the action that follows it has a binding, or null when none does.
        /// </summary>
        internal RemappableControl? ControlUsing(string path, RemappableControl control, ControlDevice device)
        {
            foreach (var other in _controls)
            {
                if (other == control)
                {
                    continue;
                }

                if (Uses(TargetOf(other), path, control, device)
                    || (_links.TryGetValue(other, out var link) && Uses(link, path, control, device)))
                {
                    return other;
                }
            }

            return null;
        }

        /// <summary>
        /// Gives the action that follows <paramref name="control"/> the control's binding on each device:
        /// its override, or none when the control has none. A control that no action follows changes nothing.
        /// </summary>
        internal void FollowLink(RemappableControl control)
        {
            if (!_links.TryGetValue(control, out var link))
            {
                return;
            }

            var target = TargetOf(control);
            var action = link.Action;
            var wasOn = action.enabled;

            // As in a rebind, the binding changes while its action is off.
            if (wasOn)
            {
                action.Disable();
            }

            foreach (var device in Devices)
            {
                var from = target.IndexOn(device);
                var to = link.IndexOn(device);

                if (from < 0 || to < 0)
                {
                    continue;
                }

                if (target.Action.bindings[from].overridePath is { } path)
                {
                    action.ApplyBindingOverride(to, path);
                }
                else
                {
                    action.RemoveBindingOverride(to);
                }
            }

            if (wasOn)
            {
                action.Enable();
            }
        }

        private static int FindBinding(InputAction action, string? part, string group)
        {
            var bindings = action.bindings;

            for (var index = 0; index < bindings.Count; index++)
            {
                var binding = bindings[index];
                var isPart = binding.isPartOfComposite && binding.name == part;
                var isSimple = part is null && !binding.isComposite && !binding.isPartOfComposite;

                if ((isPart || isSimple) && binding.groups == group)
                {
                    return index;
                }
            }

            return -1;
        }

        private void FollowLinks()
        {
            foreach (var control in _links.Keys)
            {
                FollowLink(control);
            }
        }

        private bool OverridesAllowed(InputActionAsset candidate)
        {
            foreach (var map in candidate.actionMaps)
            {
                foreach (var action in map.actions)
                {
                    foreach (var binding in action.bindings)
                    {
                        if (binding.hasOverrides
                            && (action.id == _options.id || IsOptionsControl(binding.effectivePath)))
                        {
                            return false;
                        }
                    }
                }
            }

            return true;
        }

        // True when the binding of the target on the device uses the path, in a map of the control or of its link.
        private bool Uses(Target target, string path, RemappableControl control, ControlDevice device)
        {
            var index = target.IndexOn(device);

            if (index < 0 || !HasBindingInMap(control, target.Action.actionMap))
            {
                return false;
            }

            return string.Equals(target.Action.bindings[index].effectivePath, path, StringComparison.OrdinalIgnoreCase);
        }

        private bool HasBindingInMap(RemappableControl control, InputActionMap map)
            => TargetOf(control).Action.actionMap == map
                || (_links.TryGetValue(control, out var link) && link.Action.actionMap == map);

        private Target TargetOf(RemappableControl control)
            => _targets.TryGetValue(control, out var target)
                ? target
                : throw new ArgumentOutOfRangeException(nameof(control), control, "That control cannot change.");

        private void Add(RemappableControl control, InputAction action, string? part = null)
        {
            var target = new Target(
                action,
                FindBinding(action, part, GameInputActions.KeyboardMouseGroup),
                FindBinding(action, part, GameInputActions.GamepadGroup));

            _targets.Add(control, target);
            _controls.Add(control);
        }

        // The action follows the binding of the control on each device that both have.
        private void Link(RemappableControl control, InputAction action)
            => _links.Add(control, new Target(
                action,
                FindBinding(action, null, GameInputActions.KeyboardMouseGroup),
                FindBinding(action, null, GameInputActions.GamepadGroup)));

        private readonly struct Target
        {
            private readonly int _keyboardMouse;
            private readonly int _gamepad;

            public Target(InputAction action, int keyboardMouse, int gamepad)
            {
                Action = action;
                _keyboardMouse = keyboardMouse;
                _gamepad = gamepad;
            }

            public InputAction Action { get; }

            public int IndexOn(ControlDevice device) => device switch
            {
                ControlDevice.KeyboardMouse => _keyboardMouse,
                ControlDevice.Gamepad => _gamepad,
                _ => -1,
            };
        }
    }
}

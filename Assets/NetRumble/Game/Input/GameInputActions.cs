// Ported from Godot NetRumble project.godot.
#nullable enable

using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NetRumble.Game.Input
{
    /// <summary>
    /// The game's input actions: Menu for the screens,
    /// Match for the local ship, and Shortcuts for the fixed Options key.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The Menu and Match actions replace the Godot actions that their summaries name, and keep their keys,
    /// buttons and dead zones. Game code reads these actions, never a key or a button, so a
    /// remap reaches every reader.
    /// </para>
    /// <para>
    /// One asset holds the maps, so the overrides of a remap can be saved and loaded in one
    /// piece. Each binding names its device group, keyboard and mouse or gamepad, so a screen
    /// can show or change the binding of one device. Each binding also has an ID that is the
    /// same in every run, so a saved override finds its binding again (<see cref="Remapping"/>).
    /// </para>
    /// <para>
    /// The code that makes the actions owns them, and it disposes of them at the end. The readers of a map turn
    /// it on when they need it: the screen stack turns the Menu map on and off, and the play flow turns the Match
    /// map on for each match and off after it. Shortcuts stays on until disposal. The actions also follow the
    /// device of the player's last press of a key or a button, so that a prompt names the controls of that device.
    /// </para>
    /// </remarks>
    public sealed class GameInputActions : IDisposable
    {
        /// <summary>The binding group of the keyboard and the mouse.</summary>
        internal const string KeyboardMouseGroup = "Keyboard&Mouse";

        /// <summary>The binding group of a gamepad.</summary>
        internal const string GamepadGroup = "Gamepad";

        /// <summary>
        /// A vector made from four direction parts. Each part is the strongest of its bindings,
        /// as each Godot direction action is. Mode 2 is the analog mode: a part gives its
        /// value, not only pressed or released.
        /// </summary>
        private const string AnalogVector = "2DVector(mode=2)";

        private readonly InputActionAsset _asset;
        private readonly LastPressedDevice _lastPress;
        private bool _disposed;

        public GameInputActions()
        {
            AltEnterSubmitComposite.Register();
            RawValueProcessor.Register();

            _asset = ScriptableObject.CreateInstance<InputActionAsset>();

            try
            {
                _lastPress = new LastPressedDevice();
                _asset.name = "NetRumble Input Actions";
                Menu = new MenuActions(_asset.AddActionMap("Menu"), _lastPress);
                Match = new MatchActions(_asset.AddActionMap("Match"), _lastPress);
                Options = _asset.AddActionMap("Shortcuts").AddAction("Options", InputActionType.Button);
                Options.AddBinding("<Keyboard>/f1", groups: KeyboardMouseGroup);
                Options.AddBinding("<Gamepad>/select", groups: GamepadGroup);
                StableBindingIds.Assign(_asset);
                Remapping = new ControlRemapping(_asset, Menu, Match, Options);
                Options.actionMap.Enable();
            }
            catch
            {
                _lastPress?.Dispose();
                _asset.Disable();
                UnityEngine.Object.Destroy(_asset);
                throw;
            }
        }

        /// <summary>The actions of the screens.</summary>
        public MenuActions Menu { get; }

        /// <summary>The actions of the local ship in a match.</summary>
        public MatchActions Match { get; }

        public InputAction Options { get; }

        /// <summary>The controls that the player can change, and their changes.</summary>
        public ControlRemapping Remapping { get; }

        /// <summary>
        /// The name of the key or the mouse button that <paramref name="action"/> is bound to, such as "Space", for a
        /// prompt: its first binding of the keyboard and the mouse. It follows a remap.
        /// </summary>
        public static string KeyboardControlName(InputAction action) => ControlName(action, KeyboardMouseGroup);

        /// <summary>
        /// The name of the gamepad control that <paramref name="action"/> is bound to,
        /// such as "X", for a prompt: its first gamepad binding, named by the connected gamepad,
        /// or as the XBOX controller names it when no gamepad is connected. It follows a remap.
        /// </summary>
        public static string GamepadControlName(InputAction action) => ControlName(action, GamepadGroup);

        /// <summary>
        /// Stops following the device of the last press, turns every action off and destroys the asset.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _lastPress.Dispose();
            _asset.Disable();
            UnityEngine.Object.Destroy(_asset);
        }

        // The first binding of the group that is not a composite or a part of one, as a prompt names one control. Empty
        // when the action has no such binding.
        private static string ControlName(InputAction action, string group)
        {
            if (action is null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            var bindings = action.bindings;

            for (var index = 0; index < bindings.Count; index++)
            {
                var binding = bindings[index];

                if (!binding.isComposite && !binding.isPartOfComposite && binding.groups == group)
                {
                    return ControlNames.Of(action, index);
                }
            }

            return string.Empty;
        }

        /// <summary>
        /// The Menu map: what the screens read. It replaces Godot's ui actions and its lobby
        /// keys, and it gives the screens the mouse.
        /// </summary>
        public sealed class MenuActions
        {
            /// <summary>
            /// Godot's dead zone of its ui actions: a stick moves the focus only past half of
            /// its travel. The stick is read raw first, so the Input System's own dead zone
            /// does not move that point.
            /// </summary>
            private const string StickDeadZone = RawValueProcessor.Name + ",axisDeadzone(min=0.5,max=1)";

            private readonly InputActionMap _map;
            private readonly LastPressedDevice _lastPress;

            internal MenuActions(InputActionMap map, LastPressedDevice lastPress)
            {
                _map = map;
                _lastPress = lastPress;

                Navigate = map.AddAction("Navigate", InputActionType.Value, expectedControlLayout: "Vector2");
                Navigate.AddCompositeBinding(AnalogVector)
                    .With("up", "<Keyboard>/upArrow", KeyboardMouseGroup)
                    .With("up", "<Gamepad>/dpad/up", GamepadGroup)
                    .With("up", "<Gamepad>/leftStick/up", GamepadGroup, StickDeadZone)
                    .With("down", "<Keyboard>/downArrow", KeyboardMouseGroup)
                    .With("down", "<Gamepad>/dpad/down", GamepadGroup)
                    .With("down", "<Gamepad>/leftStick/down", GamepadGroup, StickDeadZone)
                    .With("left", "<Keyboard>/leftArrow", KeyboardMouseGroup)
                    .With("left", "<Gamepad>/dpad/left", GamepadGroup)
                    .With("left", "<Gamepad>/leftStick/left", GamepadGroup, StickDeadZone)
                    .With("right", "<Keyboard>/rightArrow", KeyboardMouseGroup)
                    .With("right", "<Gamepad>/dpad/right", GamepadGroup)
                    .With("right", "<Gamepad>/leftStick/right", GamepadGroup, StickDeadZone);

                Submit = map.AddAction("Submit", InputActionType.Button);
                Submit.AddCompositeBinding(AltEnterSubmitComposite.BindingName)
                    .With("enter", "<Keyboard>/enter", KeyboardMouseGroup)
                    .With("keypadEnter", "<Keyboard>/numpadEnter", KeyboardMouseGroup)
                    .With("alt", "<Keyboard>/leftAlt", KeyboardMouseGroup)
                    .With("alt", "<Keyboard>/rightAlt", KeyboardMouseGroup);
                Submit.AddBinding("<Keyboard>/space", groups: KeyboardMouseGroup);
                Submit.AddBinding("<Gamepad>/buttonSouth", groups: GamepadGroup);

                Back = map.AddAction("Back", InputActionType.Button);
                Back.AddBinding("<Keyboard>/escape", groups: KeyboardMouseGroup);
                Back.AddBinding("<Gamepad>/buttonEast", groups: GamepadGroup);

                // The UI module tells pointers apart only through pass-through actions.
                Click = map.AddAction("Click", InputActionType.PassThrough, expectedControlLayout: "Button");
                Click.AddBinding("<Mouse>/leftButton", groups: KeyboardMouseGroup);

                Point = map.AddAction("Point", InputActionType.PassThrough, expectedControlLayout: "Vector2");
                Point.AddBinding("<Mouse>/position", groups: KeyboardMouseGroup);

                ScrollWheel =
                    map.AddAction("ScrollWheel", InputActionType.PassThrough, expectedControlLayout: "Vector2");
                ScrollWheel.AddBinding("<Mouse>/scroll", groups: KeyboardMouseGroup);

                PagePrevious = map.AddAction("PagePrevious", InputActionType.Button);
                PagePrevious.AddBinding("<Keyboard>/q", groups: KeyboardMouseGroup);
                PagePrevious.AddBinding("<Gamepad>/leftShoulder", groups: GamepadGroup);

                PageNext = map.AddAction("PageNext", InputActionType.Button);
                PageNext.AddBinding("<Keyboard>/e", groups: KeyboardMouseGroup);
                PageNext.AddBinding("<Gamepad>/rightShoulder", groups: GamepadGroup);

                ToggleReady = map.AddAction("ToggleReady", InputActionType.Button);
                ToggleReady.AddBinding("<Keyboard>/space", groups: KeyboardMouseGroup);
                ToggleReady.AddBinding("<Gamepad>/buttonWest", groups: GamepadGroup);

                ToggleMicrophone = map.AddAction("ToggleMicrophone", InputActionType.Button);
                ToggleMicrophone.AddBinding("<Keyboard>/t", groups: KeyboardMouseGroup);
                ToggleMicrophone.AddBinding("<Gamepad>/buttonNorth", groups: GamepadGroup);
            }

            /// <summary>Moves the focus: Godot's ui_up, ui_down, ui_left and ui_right.</summary>
            public InputAction Navigate { get; }

            /// <summary>Uses the focused control: Godot's ui_accept and ui_select_action.</summary>
            public InputAction Submit { get; }

            /// <summary>Leaves a screen or closes a dialog: Godot's ui_cancel and ui_back_action.</summary>
            public InputAction Back { get; }

            /// <summary>
            /// The left mouse button, for the screens. Godot's screens take mouse clicks from
            /// the engine, not from an action.
            /// </summary>
            public InputAction Click { get; }

            /// <summary>Where the mouse points, for the screens.</summary>
            public InputAction Point { get; }

            /// <summary>
            /// The mouse wheel, for the scroll lists of the screens. Godot's scroll lists take
            /// the wheel from the engine, not from an action.
            /// </summary>
            public InputAction ScrollWheel { get; }

            /// <summary>Pages back: Godot's prev3. Godot defines it, but no Godot script reads it.</summary>
            public InputAction PagePrevious { get; }

            /// <summary>Pages on: Godot's next3. Godot defines it, but no Godot script reads it.</summary>
            public InputAction PageNext { get; }

            /// <summary>Marks the player ready in the lobby, or not ready: Godot's toggle_ready.</summary>
            public InputAction ToggleReady { get; }

            /// <summary>
            /// Mutes or unmutes the player's microphone in an online lobby: Godot's open_voice_chat, which the lobby
            /// reads too. Its binding follows Match/VoiceChat (<see cref="ControlRemapping"/>), with the same default.
            /// </summary>
            public InputAction ToggleMicrophone { get; }

            /// <summary>
            /// The device of the player's last press of a key or a button, so that a screen names the controls of that
            /// device. Until the first press, it is the keyboard with the mouse.
            /// </summary>
            public ControlDevice LastPressDevice => _lastPress.Device;

            /// <summary>Turns the map on, so its actions follow the devices.</summary>
            public void Enable() => _map.Enable();

            /// <summary>
            /// Turns the map off. A key that is also on the Match map, such as Space or Escape,
            /// then reaches only the match.
            /// </summary>
            public void Disable() => _map.Disable();
        }

        /// <summary>The Match map: what the local ship reads in a match.</summary>
        public sealed class MatchActions
        {
            /// <summary>
            /// The reader applies Godot's dead zones, so these bindings read their controls raw.
            /// </summary>
            private const string Raw = RawValueProcessor.Name;

            private readonly InputActionMap _map;
            private readonly LastPressedDevice _lastPress;

            internal MatchActions(InputActionMap map, LastPressedDevice lastPress)
            {
                _map = map;
                _lastPress = lastPress;

                Move = map.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
                Move.AddCompositeBinding(AnalogVector)
                    .With("up", "<Keyboard>/w", KeyboardMouseGroup, Raw)
                    .With("up", "<Gamepad>/leftStick/up", GamepadGroup, Raw)
                    .With("down", "<Keyboard>/s", KeyboardMouseGroup, Raw)
                    .With("down", "<Gamepad>/leftStick/down", GamepadGroup, Raw)
                    .With("left", "<Keyboard>/a", KeyboardMouseGroup, Raw)
                    .With("left", "<Gamepad>/leftStick/left", GamepadGroup, Raw)
                    .With("right", "<Keyboard>/d", KeyboardMouseGroup, Raw)
                    .With("right", "<Gamepad>/leftStick/right", GamepadGroup, Raw);

                Fire = map.AddAction("Fire", InputActionType.Value, expectedControlLayout: "Vector2");
                Fire.AddCompositeBinding(AnalogVector)
                    .With("up", "<Keyboard>/upArrow", KeyboardMouseGroup, Raw)
                    .With("up", "<Gamepad>/rightStick/up", GamepadGroup, Raw)
                    .With("down", "<Keyboard>/downArrow", KeyboardMouseGroup, Raw)
                    .With("down", "<Gamepad>/rightStick/down", GamepadGroup, Raw)
                    .With("left", "<Keyboard>/leftArrow", KeyboardMouseGroup, Raw)
                    .With("left", "<Gamepad>/rightStick/left", GamepadGroup, Raw)
                    .With("right", "<Keyboard>/rightArrow", KeyboardMouseGroup, Raw)
                    .With("right", "<Gamepad>/rightStick/right", GamepadGroup, Raw);

                // LocalInput reads the mine as a level, as Godot does. So the action checks its
                // controls when the map turns on, and a key that is already held counts at once.
                DeployMine = map.AddAction("DeployMine", InputActionType.Button);
                DeployMine.wantsInitialStateCheck = true;
                DeployMine.AddBinding("<Keyboard>/space", processors: Raw, groups: KeyboardMouseGroup);
                DeployMine.AddBinding("<Gamepad>/rightTrigger", processors: Raw, groups: GamepadGroup);

                GameMenu = map.AddAction("GameMenu", InputActionType.Button);
                GameMenu.AddBinding("<Keyboard>/escape", groups: KeyboardMouseGroup);
                GameMenu.AddBinding("<Gamepad>/start", groups: GamepadGroup);

                VoiceChat = map.AddAction("VoiceChat", InputActionType.Button);
                VoiceChat.AddBinding("<Keyboard>/t", groups: KeyboardMouseGroup);
                VoiceChat.AddBinding("<Gamepad>/buttonNorth", groups: GamepadGroup);

                // The aim is a level too: a mouse button that is held when the map turns on aims at once.
                AimAtPointer = map.AddAction("AimAtPointer", InputActionType.Button);
                AimAtPointer.wantsInitialStateCheck = true;
                AimAtPointer.AddBinding("<Mouse>/leftButton", groups: KeyboardMouseGroup);
            }

            /// <summary>
            /// Flies the ship: Godot's move_up, move_down, move_left and move_right. The value
            /// is the strongest raw value of each direction, y up.
            /// </summary>
            public InputAction Move { get; }

            /// <summary>
            /// Aims and fires: Godot's fire_up, fire_down, fire_left and fire_right. The value
            /// is the strongest raw value of each direction, y up.
            /// </summary>
            public InputAction Fire { get; }

            /// <summary>
            /// Drops a mine: Godot's deploy_mine. The value is the strongest raw value of its bindings.
            /// </summary>
            public InputAction DeployMine { get; }

            /// <summary>Opens the game menu: Godot's toggle_game_menu.</summary>
            public InputAction GameMenu { get; }

            /// <summary>
            /// Godot's open_voice_chat. Godot mutes or unmutes the microphone with it in the
            /// lobby, and opens the typed text with it in a match.
            /// </summary>
            public InputAction VoiceChat { get; }

            /// <summary>
            /// While held, the ship aims and fires at the pointer: Godot's click, which only the
            /// aim reads in Godot.
            /// </summary>
            public InputAction AimAtPointer { get; }

            /// <summary>
            /// The device of the player's last press of a key or a button, so that the match names the controls of that
            /// device. It is the same device as the Menu map's.
            /// </summary>
            public ControlDevice LastPressDevice => _lastPress.Device;

            /// <summary>Turns the map on, so its actions follow the devices.</summary>
            public void Enable() => _map.Enable();

            /// <summary>Turns the map off when no match runs, so a key of the ship does nothing in the menus.</summary>
            public void Disable() => _map.Disable();
        }
    }
}

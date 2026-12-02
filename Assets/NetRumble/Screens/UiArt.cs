// The textures of the screens: logos, button icons, loading and ready-up rings, lobby panels,
// microphones and shapes. The files are MonoGame NetRumble's Content/Textures/UI/**, byte for byte,
// which Content/AssetRegistry.cs:71-94 names; they sit under Screens/Resources/NetRumble/UI.
#nullable enable

using System;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens
{
    /// <summary>The Resources path of each texture of the screens, and the loader that makes an image of one.</summary>
    /// <remarks>
    /// Each texture imports as a sprite, so a uGUI image draws it. Resources keeps one copy of
    /// each loaded sprite for the run, so a screen loads its sprites when it builds and holds no
    /// copy of its own.
    /// </remarks>
    internal static class UiArt
    {
        private const string Root = "NetRumble/UI/";

        public const string ControllerA = Root + "Controller/Controller_A";
        public const string ControllerB = Root + "Controller/Controller_B";
        public const string ControllerX = Root + "Controller/Controller_X";
        public const string ControllerY = Root + "Controller/Controller_Y";
        public const string ControllerBumperLeft = Root + "Controller/Controller_BumperLeft";
        public const string ControllerBumperRight = Root + "Controller/Controller_BumperRight";
        public const string ControllerMenu = Root + "Controller/Controller_Menu";
        public const string ControllerView = Root + "Controller/Controller_View";

        public const string LoadingRing = Root + "Loading/Loading_Ring";

        public const string LobbyColour = Root + "LobbyBackground/LobbyBackground_Color";
        public const string LobbyColourSlot = Root + "LobbyBackground/LobbyBackground_ColorSlot";
        public const string LobbyGameType = Root + "LobbyBackground/LobbyBackground_GameType";
        public const string LobbyRoster = Root + "LobbyBackground/LobbyBackground_Roster";
        public const string LobbyRules = Root + "LobbyBackground/LobbyBackground_Rules";
        public const string LobbySpaceship = Root + "LobbyBackground/LobbyBackground_Spaceship";

        public const string LogoNetRumble = Root + "Logo/Logo_NetRumble";
        public const string LogoXbox = Root + "Logo/Logo_Xbox";

        public const string MicrophoneAvailable = Root + "Microphone/Microphone_Available";
        public const string MicrophoneMuted = Root + "Microphone/Microphone_Muted";
        public const string MicrophoneTalking = Root + "Microphone/Microphone_Talking";

        public const string ReadyCheckmark = Root + "ReadyUp/ReadyUp_Checkmark";
        public const string ReadyRingBackground = Root + "ReadyUp/ReadyUp_RingBackground";
        public const string ReadyRingOutline = Root + "ReadyUp/ReadyUp_RingOutline";

        public const string ShapeLeftArrow = Root + "Shape/Shape_LeftArrow";
        public const string ShapeRightArrow = Root + "Shape/Shape_RightArrow";

        /// <summary>The sprite at <paramref name="path"/>, one of this class's paths.</summary>
        /// <exception cref="InvalidOperationException">The sprite is not in the build.</exception>
        public static Sprite Sprite(string path)
        {
            var sprite = Resources.Load<Sprite>(path);
            return sprite != null
                ? sprite
                : throw new InvalidOperationException(
                    $"The screens have no sprite at Resources/{path}. Reimport NetRumble/Screens/Resources in the Unity Editor.");
        }

        /// <summary>
        /// A new child image of the sprite at <paramref name="path"/> that fills its parent and
        /// takes no pointer input. It keeps the sprite's shape inside its rectangle, as MonoGame's
        /// TextureFit does.
        /// </summary>
        public static Image Image(RectTransform parent, string name, string path, Color tint)
        {
            var image = ScreenShapes.Area(parent, name).gameObject.AddComponent<Image>();
            image.sprite = Sprite(path);
            image.color = tint;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }
    }
}

// The root of the screens: the overlay canvas in design pixels, the notice layer above it, and the event system.
// Ported from Godot NetRumble project.godot.
#nullable enable

using System;
using NetRumble.Game.Gameplay;
using NetRumble.Game.Input;
using NetRumble.Screens.Options;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace NetRumble.Screens
{
    /// <summary>
    /// The root of every screen: an overlay canvas that fits the 1920 by 1080 design frame to
    /// the window, a second one above it for the notices over every screen, and the event
    /// system that reads the Menu actions.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The canvas scaler keeps every size in design pixels. It scales the design frame to fit
    /// the window and expands the canvas to the shape of the window, as Godot's
    /// <c>canvas_items</c> stretch with the <c>expand</c> aspect does. So the whole design
    /// frame always shows, and a window of another shape shows more space at its sides.
    /// </para>
    /// <para>
    /// The UI module of the Input System reads five Menu actions: Point, Click and ScrollWheel
    /// for the mouse, and Navigate and Submit for the keyboard and the gamepad. It gets them
    /// before it is turned on, so it never loads the Input System's default actions. It turns
    /// the five actions on when it starts, and off when it stops if it was the one that turned
    /// them on. The screen stack turns the whole Menu map on and off after that. The module gets
    /// no cancel action, because the screens read Back themselves, so that one press reaches one
    /// screen. A click on the background keeps the selection, so the keyboard and the gamepad do
    /// not lose the focus.
    /// </para>
    /// <para>
    /// The layer of the notices lies above the screens, as Godot's layer 100 does, and it has no
    /// raycaster, so a notice on it takes no input: a click goes to the screen under it.
    /// </para>
    /// <para>
    /// The code that makes the root owns it: it keeps it across scene loads and disposes of it
    /// at the end.
    /// </para>
    /// </remarks>
    public sealed class UiRoot : IDisposable
    {
        private const string CanvasName = "NetRumble Screens";
        private const string NoticeCanvasName = "NetRumble Notices";
        private const string PromptCanvasName = "NetRumble Prompts";
        private const string EventSystemName = "NetRumble Event System";

        // The notices draw over the screens, as Godot's layer 100 does over its screens.
        private const int ScreensSortingOrder = 0;
        private const int PromptsSortingOrder = 50;
        private const int NoticesSortingOrder = 100;

        private readonly GameObject _canvasObject;
        private readonly GameObject _noticeCanvasObject;
        private readonly GameObject _eventSystemObject;
        private readonly InputActionReference[] _moduleActions;
        private GameObject? _promptCanvasObject;
        private OptionsPrompt? _optionsPrompt;
        private bool _disposed;

        private UiRoot(
            RectTransform screenParent,
            RectTransform noticeParent,
            GameObject eventSystemObject,
            InputActionReference[] moduleActions)
        {
            ScreenParent = screenParent;
            NoticeParent = noticeParent;
            _canvasObject = screenParent.gameObject;
            _noticeCanvasObject = noticeParent.gameObject;
            _eventSystemObject = eventSystemObject;
            _moduleActions = moduleActions;
        }

        /// <summary>The parent of every screen: the canvas, in design pixels.</summary>
        public RectTransform ScreenParent { get; }

        /// <summary>
        /// The parent of the notices over every screen:
        /// a canvas above the screens, in design pixels, that takes no input.
        /// </summary>
        public RectTransform NoticeParent { get; }

        /// <summary>Makes the canvas and the event system.</summary>
        /// <param name="menu">The Menu actions that the UI module reads.</param>
        public static UiRoot Create(GameInputActions.MenuActions menu)
        {
            if (menu is null)
            {
                throw new ArgumentNullException(nameof(menu));
            }

            var screenParent = MakeCanvas(CanvasName, ScreensSortingOrder);
            screenParent.gameObject.AddComponent<GraphicRaycaster>();
            var noticeParent = MakeCanvas(NoticeCanvasName, NoticesSortingOrder);
            var eventSystemObject = MakeEventSystem(menu, out var moduleActions);
            return new UiRoot(screenParent, noticeParent, eventSystemObject, moduleActions);
        }

        public void ShowOptionsPrompt(ScreenStack stack, ScreenText text, PlayerOptions options, OptionsAccess access)
        {
            if (stack is null)
            {
                throw new ArgumentNullException(nameof(stack));
            }

            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (options is null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (access is null)
            {
                throw new ArgumentNullException(nameof(access));
            }

            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(UiRoot));
            }

            if (_promptCanvasObject != null)
            {
                throw new InvalidOperationException("The UI root already has an Options prompt.");
            }

            var parent = MakeCanvas(PromptCanvasName, PromptsSortingOrder);
            OptionsPrompt? prompt = null;

            try
            {
                parent.gameObject.AddComponent<GraphicRaycaster>();
                prompt = parent.gameObject.AddComponent<OptionsPrompt>();
                prompt.Configure(stack, text, options, access);
            }
            catch
            {
                if (prompt != null)
                {
                    prompt.Release();
                }

                parent.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(parent.gameObject);
                throw;
            }

            _promptCanvasObject = parent.gameObject;
            _optionsPrompt = prompt;
        }

        /// <summary>Destroys the canvas, every screen on it, and the event system.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (_optionsPrompt != null)
            {
                _optionsPrompt.Release();
            }

            _optionsPrompt = null;

            if (_promptCanvasObject != null)
            {
                _promptCanvasObject.SetActive(false);
                UnityEngine.Object.Destroy(_promptCanvasObject);
            }

            _promptCanvasObject = null;

            // Unity may have destroyed the objects already, for example when the game quits.
            if (_eventSystemObject != null)
            {
                // Off at once, so the UI module lets go of its actions before their references go.
                _eventSystemObject.SetActive(false);
                UnityEngine.Object.Destroy(_eventSystemObject);
            }

            if (_canvasObject != null)
            {
                UnityEngine.Object.Destroy(_canvasObject);
            }

            if (_noticeCanvasObject != null)
            {
                UnityEngine.Object.Destroy(_noticeCanvasObject);
            }

            foreach (var reference in _moduleActions)
            {
                UnityEngine.Object.Destroy(reference);
            }
        }

        /// <summary>An overlay canvas in design pixels, with no raycaster.</summary>
        private static RectTransform MakeCanvas(string name, int sortingOrder)
        {
            var canvasObject = new GameObject(name, typeof(RectTransform));

            try
            {
                UnityEngine.Object.DontDestroyOnLoad(canvasObject);

                var canvas = canvasObject.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = sortingOrder;

                var scaler = canvasObject.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(DesignView.Width, DesignView.Height);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
                return (RectTransform)canvasObject.transform;
            }
            catch
            {
                canvasObject.SetActive(false);
                UnityEngine.Object.Destroy(canvasObject);
                throw;
            }
        }

        private static GameObject MakeEventSystem(
            GameInputActions.MenuActions menu,
            out InputActionReference[] moduleActions)
        {
            // The UI module turns its actions on when it is turned on, so its object stays off
            // until the module has the Menu actions.
            var eventSystemObject = new GameObject(EventSystemName);
            eventSystemObject.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(eventSystemObject);

            eventSystemObject.AddComponent<EventSystem>();
            var module = eventSystemObject.AddComponent<InputSystemUIInputModule>();
            module.point = InputActionReference.Create(menu.Point);
            module.leftClick = InputActionReference.Create(menu.Click);
            module.move = InputActionReference.Create(menu.Navigate);
            module.submit = InputActionReference.Create(menu.Submit);
            module.scrollWheel = InputActionReference.Create(menu.ScrollWheel);

            // One unit for each step of the wheel, so each scroll list sets how far a step moves it.
            module.scrollDeltaPerTick = 1f;
            module.deselectOnBackgroundClick = false;
            moduleActions = new[] { module.point, module.leftClick, module.move, module.submit, module.scrollWheel };

            eventSystemObject.SetActive(true);
            return eventSystemObject;
        }
    }
}

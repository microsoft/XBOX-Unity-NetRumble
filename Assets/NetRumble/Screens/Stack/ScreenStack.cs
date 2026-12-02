// The stack of open screens: only the top screen takes input, Back reaches it once a press, and the focus stays on it.
// Ported from Godot NetRumble screen_manager.gd, and from MonoGame
// NetRumble ScreenManager.cs.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Game.Input;
using NetRumble.Screens.Focus;
using UnityEngine;
using UnityEngine.EventSystems;

namespace NetRumble.Screens
{
    /// <summary>The screens that are open, from the bottom to the top. Only the top screen takes input.</summary>
    /// <remarks>
    /// <para>
    /// A full screen hides the screens under it. A popup, such as a dialog, leaves the screen
    /// under it in view, but that screen takes no input. A covered screen keeps its state, and
    /// it gets its focus back when it is on top again.
    /// </para>
    /// <para>
    /// Back reaches the top screen once for each press. The UI module has no cancel action, so
    /// nothing else reads the press. Input reaches only the top screen, and no screen in a frame
    /// that changed the stack (<see cref="AcceptsInputFor"/>). In that frame the stack drops Back
    /// and the frame of the top screen. Each screen drops the commands of its controls
    /// (<see cref="Screen.RunCommand"/>), and the rows of a menu list also ignore the pointer's
    /// hover. So the press that opened or closed a screen does not also reach the next screen,
    /// even when the UI module handles another press later in the same frame.
    /// </para>
    /// <para>
    /// While the stack closes several screens at once, for <see cref="ReplaceAll"/>,
    /// <see cref="ReplaceFrom"/>, <see cref="CloseFrom"/> or <see cref="Dispose"/>, it shows no
    /// other screen: a close hook that tries gets an exception. The stack logs the exception of
    /// each failed close hook and still calls the other hooks, so every one of those screens
    /// closes.
    /// </para>
    /// <para>
    /// The stack turns the Menu actions on while the top screen uses them. It turns them off
    /// while a screen that the Match actions drive is on top, and while no screen is open. So
    /// a key that is on both maps, such as Space or Escape, then reaches only the match.
    /// </para>
    /// <para>
    /// The stack runs once a frame, after the event system, so the UI module has already used
    /// the frame's pointer, move and submit input when the stack reads Back. Dispose of the
    /// stack before the UI root.
    /// </para>
    /// <para>
    /// At the end of its frame, the stack tells its observers when another screen is on top, and when the focus moved,
    /// with fixed names only: the name of the screen's type, and the name of the control (<see cref="FocusName"/>).
    /// </para>
    /// </remarks>
    public sealed class ScreenStack : IDisposable
    {
        private readonly RectTransform _screenParent;
        private readonly ScreenText _text;
        private readonly PlayerPictures _pictures;
        private readonly GameInputActions.MenuActions _menu;
        private readonly MenuAudio _audio;
        private readonly List<ScreenEntry> _entries = new List<ScreenEntry>();
        private readonly FocusKeeper _focus = new FocusKeeper();
        private readonly ScreenStackRunner _runner;
        private int _changedOnFrame = -1;
        private int _steppedOnFrame = -1;
        private bool _closingRun;
        private bool _disposed;
        private Screen? _reportedTop;
        private GameObject? _reportedFocus;

        /// <param name="screenParent">The parent of every screen: <see cref="UiRoot.ScreenParent"/>.</param>
        /// <param name="text">The words and the labels of the screens.</param>
        /// <param name="pictures">The gamer pictures of the players, for the rows that name a player.</param>
        /// <param name="menu">The Menu actions. The stack reads Back from them, and turns them on and off.</param>
        /// <param name="audio">The shared sounds of menu actions.</param>
        /// <exception cref="InvalidOperationException">The screen parent already has a stack.</exception>
        public ScreenStack(
            RectTransform screenParent,
            ScreenText text,
            PlayerPictures pictures,
            GameInputActions.MenuActions menu,
            MenuAudio audio)
        {
            if (screenParent == null)
            {
                throw new ArgumentNullException(nameof(screenParent));
            }

            if (screenParent.GetComponent<ScreenStackRunner>() != null)
            {
                throw new InvalidOperationException(
                    "The screen parent already has a screen stack. Make one stack for each UI root.");
            }

            _screenParent = screenParent;
            _text = text ?? throw new ArgumentNullException(nameof(text));
            _pictures = pictures ?? throw new ArgumentNullException(nameof(pictures));
            _menu = menu ?? throw new ArgumentNullException(nameof(menu));
            _audio = audio ?? throw new ArgumentNullException(nameof(audio));
            _runner = screenParent.gameObject.AddComponent<ScreenStackRunner>();
            _runner.Drive(this);
            UpdateMenuActions();
        }

        /// <summary>
        /// Another screen is on top, after a push, a close or a replace: the name of its type, such as
        /// <c>MainMenuScreen</c>. Raised on the main thread at the end of the stack's frame, at most once a frame.
        /// </summary>
        public event Action<string>? TopShown;

        /// <summary>
        /// The control with the focus changed, or another screen is on top: the name of the top screen's type,
        /// and the fixed name of the control, or no name when nothing has the focus. Raised on the main
        /// thread at the end of the stack's frame, at most once a frame, after <see cref="TopShown"/>.
        /// </summary>
        public event Action<string, FocusName>? FocusMoved;

        private ScreenEntry? Top => _entries.Count == 0 ? null : _entries[_entries.Count - 1];

        private bool ChangedThisFrame => _changedOnFrame == Time.frameCount;

        /// <summary>Shows a screen on top of the others, and gives the focus to its first control.</summary>
        /// <exception cref="InvalidOperationException">
        /// The stack has shown this screen object before,
        /// or a close hook calls this while the stack closes several screens.
        /// </exception>
        /// <exception cref="ObjectDisposedException">The stack is disposed.</exception>
        public void Push(Screen screen)
        {
            ThrowIfCannotShow(screen);

            var covered = Top;

            if (covered != null)
            {
                // Before the cover, because a covered screen takes no input, so its selection stops counting.
                _focus.Remember(covered);
            }

            var entry = Open(screen);

            if (covered != null)
            {
                covered.Screen.NotifyCovered();
            }

            // The covered screen may have opened another screen, which then keeps the focus.
            if (Top == entry)
            {
                _focus.FocusFirst(entry);
            }
        }

        /// <summary>
        /// Closes a screen wherever it is on the stack. Nothing happens when the screen is not on
        /// the stack.
        /// </summary>
        /// <remarks>
        /// Code that opened a screen closes that screen, not the top one, because other code may
        /// have opened a screen above it since. Closing a screen under another one uncovers
        /// nothing.
        /// </remarks>
        public void Remove(Screen screen)
        {
            if (screen is null)
            {
                throw new ArgumentNullException(nameof(screen));
            }

            var index = IndexOf(screen);

            if (index < 0)
            {
                return;
            }

            var entry = _entries[index];
            var wasTop = index == _entries.Count - 1;
            _entries.RemoveAt(index);
            entry.Destroy();
            OnChanged();

            var revealed = wasTop ? Top : null;
            screen.NotifyClosed();

            // The closed screen may have opened another screen, which then stays on top.
            if (revealed == null || Top != revealed)
            {
                return;
            }

            revealed.Screen.NotifyRevealed();

            if (Top == revealed)
            {
                _focus.FocusBack(revealed);
            }
        }

        /// <summary>Closes every screen, then shows <paramref name="screen"/> as the only one.</summary>
        /// <exception cref="InvalidOperationException">
        /// The stack has shown this screen object before,
        /// or a close hook calls this while the stack closes several screens.
        /// </exception>
        /// <exception cref="ObjectDisposedException">The stack is disposed.</exception>
        public void ReplaceAll(Screen screen)
        {
            ThrowIfCannotShow(screen);
            CloseRun(0);
            Push(screen);
        }

        /// <summary>
        /// Closes <paramref name="first"/> and every screen above it, then shows
        /// <paramref name="screen"/> on top of the screens that were under <paramref name="first"/>.
        /// </summary>
        /// <remarks>
        /// The popups that a screen opened, such as a dialog over the lobby or a menu over a match,
        /// close with it in one step. The screens under it keep their state, so screens that sit over the main
        /// menu can take each other's place and keep the menu under them. The screen under them stays covered,
        /// so it hears no second cover. When the build of <paramref name="screen"/> fails,
        /// the screen under the closed ones is on top again, as after <see cref="CloseFrom"/>.
        /// </remarks>
        /// <exception cref="ArgumentException"><paramref name="first"/> is not on the stack.</exception>
        /// <exception cref="InvalidOperationException">
        /// The stack has shown <paramref name="screen"/> before,
        /// or a close hook calls this while the stack closes several screens.
        /// </exception>
        /// <exception cref="ObjectDisposedException">The stack is disposed.</exception>
        public void ReplaceFrom(Screen first, Screen screen)
        {
            if (first is null)
            {
                throw new ArgumentNullException(nameof(first));
            }

            ThrowIfCannotShow(screen);
            var index = IndexOf(first);

            if (index < 0)
            {
                throw new ArgumentException("The screen to replace is not on the stack.", nameof(first));
            }

            CloseRun(index);
            ScreenEntry entry;

            try
            {
                // The screen under the closed ones stays covered, so it hears no second cover.
                entry = Open(screen);
            }
            catch
            {
                // Nothing took the place of the closed screens, so the screen under them is on top again.
                RevealTop();
                throw;
            }

            _focus.FocusFirst(entry);
        }

        /// <summary>
        /// Closes <paramref name="first"/> and every screen above it. The screen under them is on top again,
        /// and it gets the focus back. Nothing happens when <paramref name="first"/> is not on the stack.
        /// </summary>
        public void CloseFrom(Screen first)
        {
            if (first is null)
            {
                throw new ArgumentNullException(nameof(first));
            }

            var index = IndexOf(first);

            if (index < 0)
            {
                return;
            }

            CloseRun(index);
            RevealTop();
        }

        /// <summary>True while <paramref name="screen"/> is on the stack.</summary>
        public bool Contains(Screen screen) => screen != null && IndexOf(screen) >= 0;

        /// <summary>Closes every screen, turns the Menu actions off, and stops running each frame.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            // Before the close hooks, so a hook cannot show a screen on a stack that is going away.
            _disposed = true;

            try
            {
                CloseRun(0);
            }
            finally
            {
                _menu.Disable();

                // Unity has already destroyed it when the UI root went first.
                if (_runner != null)
                {
                    UnityEngine.Object.Destroy(_runner);
                }
            }
        }

        internal bool IsAtBottom(Screen screen) => _entries.Count > 0 && ReferenceEquals(_entries[0].Screen, screen);

        /// <summary>Gives the focus to the first control of <paramref name="screen"/> when it is on top.</summary>
        internal void FocusFirst(Screen screen)
        {
            var top = Top;

            if (top != null && ReferenceEquals(top.Screen, screen))
            {
                _focus.FocusFirst(top);
            }
        }

        /// <summary>
        /// True when input may reach <paramref name="screen"/> now: the screen is on top, and the
        /// stack has not changed in this frame.
        /// </summary>
        internal bool AcceptsInputFor(Screen screen)
        {
            var top = Top;
            return top != null && ReferenceEquals(top.Screen, screen) && !ChangedThisFrame;
        }

        internal Screen? TopScreen => Top?.Screen;

        internal bool HasMatchActions
        {
            get
            {
                for (var index = 0; index < _entries.Count; index++)
                {
                    if (!_entries[index].Screen.UsesMenuActions)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        internal T? Find<T>() where T : Screen
        {
            for (var index = _entries.Count - 1; index >= 0; index--)
            {
                if (_entries[index].Screen is T screen)
                {
                    return screen;
                }
            }

            return null;
        }

        internal void CloseAbove(Screen screen)
        {
            if (screen is null)
            {
                throw new ArgumentNullException(nameof(screen));
            }

            var index = IndexOf(screen);

            if (index >= 0 && index < _entries.Count - 1)
            {
                CloseRun(index + 1);
                RevealTop();
            }
        }

        /// <summary>Runs one control command through the shared confirmation seam.</summary>
        internal void RunCommand(Screen screen, Action command)
        {
            if (!AcceptsInputFor(screen))
            {
                return;
            }

            _audio.Confirm();
            command();
        }

        /// <summary>
        /// Runs one step of a value through the shared input seam. The scroll sound plays only when the
        /// value changed, as MonoGame NetRumble's spinner plays it (UI/Widgets/Spinner.cs:161-167).
        /// </summary>
        internal void RunStep(Screen screen, Func<bool> step)
        {
            if (AcceptsInputFor(screen) && step())
            {
                _audio.Navigate();
                _steppedOnFrame = Time.frameCount;
            }
        }

        /// <summary>Runs one frame: Back, then the frame of the top screen, then the focus check.</summary>
        internal void RunFrame(float deltaSeconds)
        {
            var top = Top;

            if (top == null)
            {
                return;
            }

            if (top.Screen.UsesMenuActions && AcceptsInputFor(top.Screen) && _menu.Back.WasPressedThisFrame())
            {
                _audio.Cancel();
                top.Screen.HandleBack();
            }

            if (AcceptsInputFor(top.Screen))
            {
                top.Screen.RunFrame(deltaSeconds);
            }

            var current = Top;

            if (current != null)
            {
                _focus.Keep(current);
                ReportChanges(current.Screen);
            }
        }

        /// <summary>Tells the observers when another screen is on top, and when the focus moved.</summary>
        private void ReportChanges(Screen top)
        {
            var newTop = !ReferenceEquals(top, _reportedTop);

            if (newTop)
            {
                _reportedTop = top;
                TopShown?.Invoke(top.GetType().Name);
            }

            var events = EventSystem.current;
            var selected = events != null ? events.currentSelectedGameObject : null;
            var focusMoved = selected != _reportedFocus;

            if (!newTop && focusMoved && selected != null && _steppedOnFrame != Time.frameCount)
            {
                _audio.Navigate();
            }

            if (newTop || focusMoved)
            {
                _reportedFocus = selected;
                FocusMoved?.Invoke(top.GetType().Name, FocusNameTag.Of(selected));
            }
        }

        private void ThrowIfCannotShow(Screen screen)
        {
            if (screen is null)
            {
                throw new ArgumentNullException(nameof(screen));
            }

            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(ScreenStack));
            }

            if (_closingRun)
            {
                throw new InvalidOperationException(
                    "The screen stack is closing several screens, so it shows no other screen now. "
                        + "Show the next screen after the close.");
            }

            if (screen.HasBeenShown)
            {
                throw new InvalidOperationException(
                    $"The screen stack has shown this {screen.GetType().Name} before. Make a new one to show the screen again.");
            }
        }

        private int IndexOf(Screen screen)
        {
            for (var i = 0; i < _entries.Count; i++)
            {
                if (ReferenceEquals(_entries[i].Screen, screen))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Builds a screen, and puts it on top. When its build fails, nothing of it stays.</summary>
        private ScreenEntry Open(Screen screen)
        {
            var entry = ScreenEntry.Create(screen, _screenParent);

            try
            {
                screen.Show(this, _text, _pictures, entry.Root);
            }
            catch
            {
                entry.Destroy();
                throw;
            }

            _entries.Add(entry);
            OnChanged();

            if (screen.OpensWithErrorCue)
            {
                _audio.Error();
            }

            return entry;
        }

        /// <summary>Tells the top screen that it is on top again, and gives it the focus back.</summary>
        private void RevealTop()
        {
            var revealed = Top;

            if (revealed == null)
            {
                return;
            }

            revealed.Screen.NotifyRevealed();

            // The revealed screen may have opened another screen, which then keeps the focus.
            if (Top == revealed)
            {
                _focus.FocusBack(revealed);
            }
        }

        /// <summary>
        /// Closes the screen at <paramref name="index"/> and every screen above it, from the top down. Meanwhile
        /// no close hook can show another screen, and a failed hook does not stop the close of the other screens.
        /// </summary>
        private void CloseRun(int index)
        {
            if (index < 0 || index >= _entries.Count)
            {
                return;
            }

            var closing = _entries.GetRange(index, _entries.Count - index).ToArray();
            _entries.RemoveRange(index, closing.Length);

            for (var i = closing.Length - 1; i >= 0; i--)
            {
                closing[i].Destroy();
            }

            OnChanged();
            _closingRun = true;

            try
            {
                for (var i = closing.Length - 1; i >= 0; i--)
                {
                    NotifyClosedAndLogFailure(closing[i].Screen);
                }
            }
            finally
            {
                _closingRun = false;
            }
        }

        /// <summary>
        /// Calls the close hook of one screen of a bulk close. The log keeps the exception of a
        /// failed hook, as uGUI's event system keeps the exception of a failed handler, so the
        /// other screens still close.
        /// </summary>
        private static void NotifyClosedAndLogFailure(Screen screen)
        {
            try
            {
                screen.NotifyClosed();
            }
            catch (Exception failure)
            {
                Debug.LogException(failure);
            }
        }

        private void OnChanged()
        {
            _changedOnFrame = Time.frameCount;
            UpdateLooks();
            UpdateMenuActions();
        }

        /// <summary>The top screen takes input. Each screen under an unbroken run of popups stays in view.</summary>
        private void UpdateLooks()
        {
            var inView = true;

            for (var i = _entries.Count - 1; i >= 0; i--)
            {
                var entry = _entries[i];

                if (i == _entries.Count - 1)
                {
                    entry.ShowOnTop();
                }
                else if (inView)
                {
                    entry.ShowUnderPopup();
                }
                else
                {
                    entry.Hide();
                }

                inView = inView && entry.Screen.IsPopup;
            }
        }

        private void UpdateMenuActions()
        {
            var top = Top;

            if (top != null && top.Screen.UsesMenuActions)
            {
                _menu.Enable();
            }
            else
            {
                _menu.Disable();
            }
        }
    }
}

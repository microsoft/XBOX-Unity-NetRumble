// The base of every screen: it builds its objects in code, names the control with the first focus, and answers Back.
// Ported from Godot NetRumble screen.gd.
#nullable enable

using System;
using UnityEngine;
using UnityEngine.UI;

// The root namespace of the assembly, not a folder namespace: a screen in any folder of the assembly then
// finds this class before UnityEngine.Screen.
namespace NetRumble.Screens
{
    /// <summary>
    /// The base of every screen. A screen builds its uGUI objects in code when the
    /// <see cref="ScreenStack"/> shows it, and the stack destroys them when the screen closes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A screen object shows once. Its constructor takes what configures it, so the screen is
    /// ready before the stack builds it. To show the same screen again, make a new object.
    /// </para>
    /// <para>
    /// Each screen names the control that gets the focus first. The member is abstract, so a
    /// screen that does not name one does not compile, and a gamepad player always finds a
    /// control with the focus when a screen opens. A screen with nothing to focus, such as a
    /// loading screen without Cancel, names none.
    /// </para>
    /// <para>
    /// Only the top screen takes input, and no screen takes input in a frame that changed the
    /// stack. A control of the screen runs its command through <see cref="RunCommand"/>, as the
    /// rows of a menu list do, so the screen drops a command that arrives when it takes no input.
    /// Back reaches the top screen once for each press. By default, Back closes the screen, and
    /// the screen at the bottom of the stack ignores Back.
    /// </para>
    /// </remarks>
    public abstract class Screen
    {
        private const string NotShownMessage = "The screen stack has not shown this screen yet.";

        private ScreenStack? _stack;
        private ScreenText? _text;
        private PlayerPictures? _pictures;

        /// <summary>True for a screen, such as a dialog, that leaves the screen under it in view.</summary>
        public virtual bool IsPopup => false;

        /// <summary>
        /// True for a screen that the Menu actions drive. A screen that the Match actions drive
        /// returns false, and the stack turns the Menu actions off while that screen is on top.
        /// </summary>
        public virtual bool UsesMenuActions => true;

        public virtual bool CanOpenOptions => true;

        /// <summary>True once a stack has taken this screen, even after it closed.</summary>
        internal bool HasBeenShown => _stack != null;

        /// <summary>
        /// True while input may reach this screen: it is on top of the stack, and the stack has not
        /// changed in this frame.
        /// </summary>
        internal bool TakesInput => _stack != null && _stack.AcceptsInputFor(this);

        /// <summary>The control that gets the focus first, for the stack.</summary>
        internal Selectable? FirstFocusTarget => FirstFocus;

        /// <summary>The control that gets the focus first, or null when the screen has nothing to focus.</summary>
        protected abstract Selectable? FirstFocus { get; }

        /// <summary>The stack that shows this screen. Use it to open the next screen.</summary>
        protected ScreenStack Stack => _stack ?? throw new InvalidOperationException(NotShownMessage);

        /// <summary>The words and the labels of the screens, for the screen and for its controls.</summary>
        protected internal ScreenText Text => _text ?? throw new InvalidOperationException(NotShownMessage);

        /// <summary>The gamer pictures of the players, for the rows of the screen that name a player.</summary>
        protected PlayerPictures Pictures => _pictures ?? throw new InvalidOperationException(NotShownMessage);

        /// <summary>True while this screen is at the bottom of the stack.</summary>
        protected bool IsRoot => _stack != null && _stack.IsAtBottom(this);

        /// <summary>
        /// Gives the screen its stack, its text and the players' pictures, then builds the screen under its root.
        /// </summary>
        internal void Show(ScreenStack stack, ScreenText text, PlayerPictures pictures, RectTransform root)
        {
            _stack = stack;
            _text = text;
            _pictures = pictures;
            Build(root);
        }

        internal void HandleBack() => OnBack();

        /// <summary>
        /// Runs a command of one of the screen's controls, such as the press of a button, only
        /// while input may reach the screen. The stack decides that (<see cref="TakesInput"/>), so
        /// a press that arrives after the stack changed in this frame, or on a screen that is no
        /// longer on top, does nothing.
        /// </summary>
        internal void RunCommand(Action command)
        {
            if (_stack != null)
            {
                _stack.RunCommand(this, command);
            }
        }

        /// <summary>
        /// Runs one step of a value of one of the screen's controls, only while input may reach the screen, as
        /// <see cref="RunCommand"/> does. <paramref name="step"/> tells whether the value changed.
        /// </summary>
        internal void RunStep(Func<bool> step)
        {
            if (_stack != null)
            {
                _stack.RunStep(this, step);
            }
        }

        internal void RunFrame(float deltaSeconds) => OnFrame(deltaSeconds);

        internal void NotifyCovered() => OnCovered();

        internal void NotifyRevealed() => OnRevealed();

        internal void NotifyClosed() => OnClosed();

        /// <summary>True when opening this screen reports an error to the player.</summary>
        internal virtual bool OpensWithErrorCue => false;

        /// <summary>Builds the uGUI objects of the screen under its root, which fills the canvas.</summary>
        protected abstract void Build(RectTransform root);

        /// <summary>Back reached this screen. By default it closes the screen, unless the screen is the root.</summary>
        protected virtual void OnBack()
        {
            if (!IsRoot)
            {
                Close();
            }
        }

        /// <summary>Runs once a frame while the screen is on top.</summary>
        /// <param name="deltaSeconds">The time since the last frame, in seconds.</param>
        protected virtual void OnFrame(float deltaSeconds)
        {
        }

        /// <summary>Another screen now covers this one.</summary>
        protected virtual void OnCovered()
        {
        }

        /// <summary>The screen above this one closed, so this screen is on top again.</summary>
        protected virtual void OnRevealed()
        {
        }

        /// <summary>
        /// The screen left the stack. Its objects are already off, and they go at the end of the frame.
        /// </summary>
        protected virtual void OnClosed()
        {
        }

        /// <summary>Takes this screen off the stack. Nothing happens when it is not on the stack.</summary>
        protected void Close()
        {
            if (_stack != null)
            {
                _stack.Remove(this);
            }
        }

        /// <summary>
        /// Gives the focus to the screen's first control now, for example after the screen shows
        /// other rows. Nothing happens while the screen is not on top.
        /// </summary>
        protected void FocusFirst()
        {
            if (_stack != null)
            {
                _stack.FocusFirst(this);
            }
        }
    }
}

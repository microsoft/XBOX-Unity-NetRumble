// The look of a dialog: the shade over the screens, and the panel in the middle with its title bar, message and border.
// Ported from Godot NetRumble dialog_box.tscn and netrumble.tres. The sizes are
// MonoGame NetRumble's DialogBox: UI/ScreenManager.cs:268-291 (title bar 84, paddings, width 920, at least 460 high).
#nullable enable

using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Dialogs
{
    /// <summary>
    /// The look of a dialog: a shade over the screens, and in the middle a panel with a title bar,
    /// a body with the message, and a border. The dialogs of the screen stack,
    /// the notices over every screen and the entries of a text share it, so they look the same.
    /// </summary>
    /// <remarks>
    /// Nothing that it builds is a raycast target or can take the focus. A dialog adds its row of buttons to the body,
    /// under the message; an entry adds its field and its buttons to an empty body. The shade, the panel,
    /// the title bar and the border come from the shell that every popup shares (<see cref="PopupPanel"/>).
    /// </remarks>
    internal static class DialogPanel
    {
        private const float PanelWidth = 920f;
        private const float MinPanelHeight = 460f;
        private const float TitleBarHeight = 84f;
        private const int MessageSideMargin = 48;
        private const int MessageTopPadding = 32;
        private const float MessageBottomPadding = 32f;
        private const int ButtonAreaBottomMargin = 20;

        /// <summary>
        /// Builds a dialog with the colours of the game's title bars. Returns the body, under the message.
        /// </summary>
        public static RectTransform Build(RectTransform root, ScreenText text, string title, string message)
            => Build(root, text, title, message, ScreenColours.TitleBar, ScreenColours.Accent);

        /// <summary>
        /// Builds a dialog that reports a failure, with the colours of a
        /// failure in its title bar. Returns the body, under the message.
        /// </summary>
        public static RectTransform BuildFailure(RectTransform root, ScreenText text, string title, string message)
            => Build(root, text, title, message, ScreenColours.FailureTitleBar, ScreenColours.FailureTitleLine);

        /// <summary>
        /// Builds a popup with the look of a dialog and no message, such as the entry of a text,
        /// with the colours of the game's title bars. Returns the empty body: the popup adds its own content to it.
        /// </summary>
        public static RectTransform BuildEmpty(RectTransform root, ScreenText text, string title)
            => BuildShell(root, text, title, ScreenColours.TitleBar, ScreenColours.Accent).Body;

        /// <summary>
        /// Builds a popup like <see cref="BuildEmpty"/> whose title is a player's name, such as the player's actions.
        /// A name is not the game's text, so the title shows it as it is, never as markup.
        /// </summary>
        public static RectTransform BuildEmptyForName(RectTransform root, ScreenText text, string name)
        {
            var shell = BuildShell(root, text, name, ScreenColours.TitleBar, ScreenColours.Accent);
            shell.Title.richText = false;
            return shell.Body;
        }

        private static RectTransform Build(
            RectTransform root,
            ScreenText text,
            string title,
            string message,
            Color titleBar,
            Color titleLine)
        {
            var body = BuildShell(root, text, title, titleBar, titleLine).Body;

            // A message can hold a player's name, so its words show as they are, never as markup.
            text.Label(body, "Message", message, TextStyles.DialogMessage).richText = false;
            return body;
        }

        /// <summary>
        /// The panel with its title bar, an empty body and the border. The content of the body draws under the border.
        /// </summary>
        private static (RectTransform Body, TextMeshProUGUI Title) BuildShell(
            RectTransform root,
            ScreenText text,
            string title,
            Color titleBar,
            Color titleLine)
        {
            var panel = PopupPanel.Open(root, PanelWidth);
            panel.GetComponent<LayoutElement>().minHeight = MinPanelHeight;
            var bar = PopupPanel.TitleBar(panel, TitleBarHeight, titleBar, titleLine);
            var titleLabel = text.Label(bar, "Title", title, TextStyles.DialogTitle);
            var body = BuildBody(panel);

            // Last, so it draws over the title bar and the body, with all that the body gets later.
            PopupPanel.Border(panel);
            return (body, titleLabel);
        }

        /// <summary>
        /// The body, which stacks its content from the top: a dialog's message, then its row of buttons.
        /// </summary>
        private static RectTransform BuildBody(RectTransform panel)
        {
            var body = ScreenShapes.Child(panel, "Body");
            var layout = body.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding =
                new RectOffset(MessageSideMargin, MessageSideMargin, MessageTopPadding, ButtonAreaBottomMargin);
            layout.spacing = MessageBottomPadding;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return body;
        }
    }
}

// Moves a scroll list so that the selected row is in view, as a gamepad can move the focus past the visible rows.
// Ported from Godot NetRumble gameplay-reference.md.
#nullable enable

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NetRumble.Screens.Focus
{
    /// <summary>Moves its scroll list so that a newly selected row in it is fully in view.</summary>
    /// <remarks>
    /// Without it, a gamepad moves the focus onto rows outside the visible part, and nothing on
    /// the screen changes, which looks the same as navigation that does not work. It moves the
    /// list only when the selection changes, so the mouse wheel can still move the list away
    /// from the selected row.
    /// </remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ScrollRect))]
    internal sealed class ScrollToFocus : MonoBehaviour
    {
        private ScrollRect? _scroll;
        private GameObject? _lastSelected;

        private void Awake() => _scroll = GetComponent<ScrollRect>();

        private void LateUpdate()
        {
            var events = EventSystem.current;
            var selected = events != null ? events.currentSelectedGameObject : null;

            if (selected == _lastSelected)
            {
                return;
            }

            _lastSelected = selected;

            if (selected != null)
            {
                Reveal(selected.transform);
            }
        }

        private void Reveal(Transform selected)
        {
            if (_scroll == null)
            {
                return;
            }

            var content = _scroll.content;
            var viewport = _scroll.viewport;

            if (content == null || viewport == null || !selected.IsChildOf(content))
            {
                return;
            }

            // The rows may have changed in this frame, so their places must be current first.
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);

            var row = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, selected);
            var view = viewport.rect;
            float overlap;

            if (row.max.y > view.yMax)
            {
                overlap = row.max.y - view.yMax;
            }
            else if (row.min.y < view.yMin)
            {
                overlap = row.min.y - view.yMin;
            }
            else
            {
                return;
            }

            _scroll.StopMovement();
            content.anchoredPosition -= new Vector2(0f, overlap);
        }
    }
}

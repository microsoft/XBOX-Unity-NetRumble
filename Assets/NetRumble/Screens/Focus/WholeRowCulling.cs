// Hides the rows of a scroll list that are fully outside its viewport.
// Ported from MonoGame NetRumble UI/Widgets/MenuList.cs:317-330 (rows out of the panel are skipped, not clipped).
#nullable enable

using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Focus
{
    /// <summary>
    /// A hidden row does not catch the pointer, so a row that the player cannot see cannot be clicked.
    /// </summary>
    [DefaultExecutionOrder(1)]
    internal sealed class WholeRowCulling : MonoBehaviour
    {
        private const float MostAbove = 30f;
        private const float MostBelow = 40f;
        private readonly Vector3[] _corners = new Vector3[4];
        private RectTransform? _viewport;
        private RectTransform? _content;

        public void Watch(RectTransform viewport, RectTransform content)
        {
            _viewport = viewport;
            _content = content;
        }

        private void LateUpdate()
        {
            if (_viewport == null || _content == null)
            {
                return;
            }

            _viewport.GetWorldCorners(_corners);
            var bottom = _corners[0].y;
            var top = _corners[1].y;
            var scale = _viewport.lossyScale.y;
            Cull(_content, bottom, top, bottom - (MostBelow * scale), top + (MostAbove * scale));
        }

        // A child with a vertical layout is a list of rows, such as a MenuList inside the content,
        // so its rows are culled one by one; any other child is one row.
        private void Cull(RectTransform parent, float viewBottom, float viewTop, float lowest, float highest)
        {
            for (var i = 0; i < parent.childCount; i++)
            {
                if (!(parent.GetChild(i) is RectTransform row))
                {
                    continue;
                }

                if (row.TryGetComponent<VerticalLayoutGroup>(out _))
                {
                    Cull(row, viewBottom, viewTop, lowest, highest);
                    continue;
                }

                row.GetWorldCorners(_corners);
                var rowTop = _corners[1].y;
                var rowBottom = _corners[0].y;
                var shown = rowTop >= viewBottom && rowBottom <= viewTop && rowBottom >= lowest && rowTop <= highest;

                if (!row.TryGetComponent<CanvasGroup>(out var group))
                {
                    if (shown)
                    {
                        continue;
                    }

                    group = row.gameObject.AddComponent<CanvasGroup>();
                }

                group.alpha = shown ? 1f : 0f;
                group.blocksRaycasts = shown;
            }
        }
    }
}

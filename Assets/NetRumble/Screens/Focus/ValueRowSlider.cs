#nullable enable

using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace NetRumble.Screens.Focus
{
    [DisallowMultipleComponent]
    internal sealed class ValueRowSlider : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
        IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private ValueRowControl? _row;
        private RectTransform? _track;
        private int _pointerId;
        private bool _pressed;

        internal void Configure(ValueRowControl row, RectTransform track)
        {
            if (_row is not null)
            {
                throw new InvalidOperationException("The slider track is already configured.");
            }

            if (row == null)
            {
                throw new ArgumentNullException(nameof(row));
            }

            if (track == null)
            {
                throw new ArgumentNullException(nameof(track));
            }

            _row = row;
            _track = track;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || _row == null || !_row.CanTakeInput)
            {
                return;
            }

            _pointerId = eventData.pointerId;
            _pressed = true;
            SetFromPointer(eventData);
        }

        public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;

        public void OnBeginDrag(PointerEventData eventData) => Drag(eventData);

        public void OnDrag(PointerEventData eventData) => Drag(eventData);

        public void OnPointerUp(PointerEventData eventData) => Release(eventData);

        public void OnEndDrag(PointerEventData eventData) => Release(eventData);

        private void Drag(PointerEventData eventData)
        {
            if (!_pressed || eventData.pointerId != _pointerId)
            {
                return;
            }

            if (_row == null || !_row.CanTakeInput)
            {
                _pressed = false;
                return;
            }

            SetFromPointer(eventData);
        }

        private void SetFromPointer(PointerEventData eventData)
        {
            if (_track == null || _row == null || _track.rect.width <= 0f)
            {
                return;
            }

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _track, eventData.position, eventData.pressEventCamera, out var point))
            {
                var rectangle = _track.rect;
                _row.SetByPointer(Mathf.Clamp01((point.x - rectangle.xMin) / rectangle.width));
            }
        }

        private void Release(PointerEventData eventData)
        {
            if (eventData.pointerId == _pointerId)
            {
                _pressed = false;
            }
        }

        private void OnDisable() => _pressed = false;

        private void OnDestroy()
        {
            _pressed = false;
            _row = null;
            _track = null;
        }
    }
}

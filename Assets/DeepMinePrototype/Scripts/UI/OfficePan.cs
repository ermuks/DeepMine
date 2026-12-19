using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace DeepMine
{
    // The room is panned in canvas units. Screen-space drag distances must first
    // be converted to the same units, including when a window has been resized.
    internal sealed class OfficePan : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private float dragged, edgeTime, side;
        private bool dragging;
        internal float Fraction { get; private set; } = .68f;
        internal bool Dragging => dragging;
        internal void Frame(float fraction) => Fraction = Mathf.Clamp01(fraction);
        internal float Sensitivity { get; set; } = 1f;

        public void OnBeginDrag(PointerEventData e)
        {
            dragging = e.button == PointerEventData.InputButton.Left;
            if (dragging) e.eligibleForClick = false;
        }
        public void OnDrag(PointerEventData e)
        {
            if (dragging && e.button == PointerEventData.InputButton.Left) dragged += e.delta.x;
        }
        public void OnEndDrag(PointerEventData e) => dragging = false;
        private void OnDisable() { dragging = false; dragged = edgeTime = 0f; }

        internal void Read(Vector2 pointer, float roomWidth, float viewportWidth, float dt)
        {
            if (!Application.isFocused && !Application.isBatchMode) return;
            float width = ViewSize.Width;
            float height = ViewSize.Height;
            if (width <= 0 || pointer == Vector2.zero || pointer.x < 0 || pointer.y < 0 ||
                pointer.x > width || pointer.y > height) return;

            var mouse = Mouse.current;
            float wheel = mouse == null ? 0 : mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > .01f)
                Sensitivity = Mathf.Clamp(Sensitivity + Mathf.Sign(wheel) * .15f, .25f, 2.5f);
            float band = Mathf.Clamp(width * .055f, 28f, 130f);
            float edge = Mathf.Clamp01(1f - Mathf.Min(pointer.x, width - pointer.x) / band);
            float direction = pointer.x < width * .5f ? -1f : 1f;
            bool held=dragging || (mouse != null && mouse.leftButton.isPressed);
            if (held || edge<.48f || side!=direction) edgeTime=0;
            else edgeTime+=Mathf.Min(.05f,dt);
            side=direction;
            float boost=Mathf.Clamp(roomWidth/viewportWidth*.78f,1,5f);
            float ramp=Mathf.SmoothStep(1,boost,Mathf.Clamp01((edgeTime-.4f)/.92f));
            float travel = held ? 0f :
                direction * Mathf.SmoothStep(0f, 1f, edge) * Sensitivity * .48f * ramp * Mathf.Min(.05f, dt);
            Fraction = Mathf.Clamp01(Fraction + (travel - dragged / width) *
                                     viewportWidth / Mathf.Max(1, roomWidth - viewportWidth));
            dragged = 0f;
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeepMine
{
    // Keep the hit rectangle fixed when the painted sign depresses.
    internal sealed class TitleAction : Button
    {
        internal Action<bool,bool> Paint;
        internal Action PointerMoved;
        private bool over, held, focused;

        internal void ClearHover()
        {
            if (!over) return;
            MineAudio.ExitHover(this);
            over = false;
            Refresh();
        }

        internal void Focus(bool focus)
        {
            focused = focus;
            if (focus) over = false;
            Refresh();
        }

        private void Refresh() => Paint?.Invoke(over || focused, held && over);

        public override void OnPointerEnter(PointerEventData e)
        {
            base.OnPointerEnter(e);
            if (!IsInteractable()) return;
            if (e.delta.sqrMagnitude > 0f) PointerMoved?.Invoke();
            over = true;
            MineAudio.EnterHover(this, e);
            Refresh();
        }

        public override void OnPointerExit(PointerEventData e)
        {
            base.OnPointerExit(e);
            over = false;
            MineAudio.ExitHover(this);
            Refresh();
        }

        public override void OnPointerDown(PointerEventData e)
        {
            base.OnPointerDown(e);
            if (e.button != PointerEventData.InputButton.Left || !IsInteractable()) return;
            PointerMoved?.Invoke();
            MineAudio.ExitHover(this);
            held = over = true;
            Refresh();
        }

        public override void OnPointerUp(PointerEventData e)
        {
            base.OnPointerUp(e);
            held = false;
            Refresh();
        }

        protected override void OnDisable()
        {
            MineAudio.ExitHover(this);
            over = held = focused = false;
            base.OnDisable();
        }
    }
}

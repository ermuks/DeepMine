using System;
using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// The interface clock. Unscaled, so the UI keeps moving while the mine is paused; the recorder pins it to one video
    /// frame per rendered frame (FixedStep) so captured motion plays at true speed however long a frame took to save.
    /// </summary>
    public static class UiTime
    {
        /// <summary>Above zero: every frame advances the UI by exactly this many seconds.</summary>
        public static float FixedStep;
        /// <summary>A hitch is played slower rather than skipped: no UI frame counts for more than this.</summary>
        private const float MaxStep = 0.05f;
        private static float delta;
        private static float now;
        private static int frame = -1;

        public static float Delta
        {
            get
            {
                Sync();
                return delta;
            }
        }

        public static float Now
        {
            get
            {
                Sync();
                return now;
            }
        }

        private static void Sync()
        {
            int f = Time.frameCount;
            if (f == frame)
            { return; }
            frame = f;
            delta = FixedStep > 0f ? FixedStep : Mathf.Min(Time.unscaledDeltaTime, MaxStep);
            now += delta;
        }
    }

    public enum Ease : byte
    {
        Linear,
        /// <summary>Entering: fast start, soft landing.</summary>
        OutCubic,
        /// <summary>Leaving: soft start, fast end.</summary>
        InCubic,
        InOutCubic,
        /// <summary>Lands 10 % past the end and settles.</summary>
        OutBack,
        /// <summary>Lands 30 % past the end and settles. Only for small distances (a button let go: 0.95 to 1 peaks at 1.015).</summary>
        Release,
        /// <summary>Lands 25 % past the end and settles: a badge that appears (0 to 1.25 to 1).</summary>
        Pop,
        /// <summary>Lands 50 % past the end and settles: a small swell (0.92 to 1.04 to 1, the sell button turning amber).</summary>
        Swell
    }

    /// <summary>
    /// The one tween runner of the interface, ticked from HudController.Tick. A fixed array of structs: starting, running
    /// and ending a tween allocates nothing. It moves only what is cheap to move: CanvasGroup alpha, RectTransform scale
    /// and anchored position, and the CanvasRenderer colour (no mesh rebuild, no layout).
    /// A new tween on the same target and channel takes over from the value the old one had reached.
    /// </summary>
    public static class UiMotion
    {
        private const int Capacity = 192;
        private const byte ChAlpha = 0;
        private const byte ChScale = 1;
        private const byte ChPos = 2;
        private const byte ChTint = 3;
        private const byte ChShake = 4;
        private const byte ChScaleX = 5;
        private const byte ChScaleY = 6;
        /// <summary>A tween started on a heavy frame (a window being built) must not lose its opening to that frame's length.</summary>
        private const float FirstStep = 1f / 60f;

        /// <summary>
        /// What UiMotion has added to the anchoredPosition of one control: the shift that keeps a pressed button centred
        /// and the swing of a shake. The control keeps the record (a held press has no running tween). It remembers the
        /// position it last wrote: a rect found anywhere else was re-placed by its owner (a layout pass, UiKit.Place,
        /// a Pos tween), so the offsets start again from that place instead of being taken off it later.
        /// </summary>
        public sealed class Nudge
        {
            internal Vector2 Shift;
            internal float Shake;
            internal Vector2 Applied;
            internal Vector2 Written;
            /// <summary>
            /// The control's raycast target: while it is scaled, its raycast padding grows by what the scale took off,
            /// so the area that takes the click stays the size it had at rest (a press 2 px inside an edge stays inside).
            /// </summary>
            public UnityEngine.UI.Graphic Hit;
        }

        private struct Tween
        {
            public CanvasGroup Group;
            public RectTransform Rect;
            public CanvasRenderer Renderer;
            public byte Channel;
            public Ease Ease;
            public bool Fresh;
            public float Elapsed;
            public float Duration;
            public Vector4 From;
            public Vector4 To;
            /// <summary>Scale: keep the rect's centre in place through this record. Shake: swing through it (null: Offset and Written below).</summary>
            public Nudge Nudge;
            public float Offset;
            public Vector2 Written;
            public Action Done;
        }

        private static readonly Tween[] tweens = new Tween[Capacity];
        // As long as the tween array: every tween may end in the same frame and none of their callbacks may be lost.
        private static readonly Action[] done = new Action[Capacity];
        private static int count;

        /// <summary>Tweens running now (for the performance overlay and tests).</summary>
        public static int Active
        {
            get { return count; }
        }

        /// <summary>Drops every tween without finishing it: the HUD is being rebuilt and its objects are gone.</summary>
        public static void Clear()
        {
            for (int i = 0; i < count; i++)
            {
                tweens[i] = default(Tween);
            }
            count = 0;
        }

        // ------------------------------------------------------------------ start

        public static void Alpha(CanvasGroup g, float to, float duration, Ease ease = Ease.OutCubic, float delay = 0f, Action onDone = null)
        {
            if (g == null)
            { return; }
            int i = FindGroup(g);
            // Already there and nothing running: no slot, no work (asked for every frame by some owners).
            if (i < 0 && delay <= 0f && g.alpha == to)
            {
                Finish(onDone);
                return;
            }
            if (duration <= 0f && delay <= 0f)
            {
                Drop(i);
                g.alpha = to;
                Finish(onDone);
                return;
            }
            i = Slot(i);
            if (i < 0)
            {
                g.alpha = to;
                Finish(onDone);
                return;
            }
            tweens[i].Group = g;
            tweens[i].Channel = ChAlpha;
            tweens[i].From = new Vector4(g.alpha, 0f, 0f, 0f);
            tweens[i].To = new Vector4(to, 0f, 0f, 0f);
            Begin(i, duration, ease, delay, onDone);
        }

        /// <summary>Uniform scale about the pivot (a menu growing out of its anchor corner).</summary>
        public static void Scale(RectTransform rt, float to, float duration, Ease ease = Ease.OutCubic, float delay = 0f, Action onDone = null)
        {
            StartScale(rt, to, duration, ease, delay, onDone, null);
        }

        /// <summary>
        /// Uniform scale about the middle of the rect whatever its pivot is (a pressed button). nudge: the control's own
        /// record, the same one for every call on that rect (and for its shakes).
        /// </summary>
        public static void ScaleCentred(RectTransform rt, Nudge nudge, float to, float duration, Ease ease = Ease.OutCubic)
        {
            StartScale(rt, to, duration, ease, 0f, null, nudge);
        }

        /// <summary>
        /// "Reduce motion" (BACKLOG UC-13): whatever moves or changes size through here is simply at its end state -
        /// slides, pops, the press of a button, a chip's new width. Fades and colour changes stay (they are not motion).
        /// A delayed tween keeps its delay, so the order of things is the same. The shake of a refusal stays too: it is
        /// 0.2 s of a few pixels and the only answer some refusals have.
        /// </summary>
        private static float Moving(float duration, float delay)
        {
            if (!DeviceSettings.ReduceMotion)
            { return duration; }
            return delay > 0f ? Mathf.Min(duration, 0.01f) : 0f;
        }

        private static void StartScale(RectTransform rt, float to, float duration, Ease ease, float delay, Action onDone, Nudge nudge)
        {
            if (rt == null)
            { return; }
            duration = Moving(duration, delay);
            int i = FindRect(rt, ChScale);
            if (i < 0 && delay <= 0f && nudge == null && rt.localScale.x == to && rt.localScale.y == to)
            {
                Finish(onDone);
                return;
            }
            if (duration <= 0f && delay <= 0f)
            {
                Drop(i);
                SetScale(rt, to, nudge);
                Finish(onDone);
                return;
            }
            i = Slot(i);
            if (i < 0)
            {
                SetScale(rt, to, nudge);
                Finish(onDone);
                return;
            }
            tweens[i].Rect = rt;
            tweens[i].Channel = ChScale;
            tweens[i].Nudge = nudge;
            tweens[i].From = new Vector4(rt.localScale.x, 0f, 0f, 0f);
            tweens[i].To = new Vector4(to, 0f, 0f, 0f);
            Begin(i, duration, ease, delay, onDone);
        }

        /// <summary>
        /// Width only, about the pivot: a chip's face that grows or shrinks to its new width while its neighbours slide
        /// (the money chip). Its children are scaled with it: counter-scale what must keep its shape.
        /// </summary>
        public static void ScaleX(RectTransform rt, float to, float duration, Ease ease = Ease.OutCubic, float delay = 0f)
        {
            ScaleAxis(rt, ChScaleX, to, duration, ease, delay);
        }

        /// <summary>Height only, about the pivot: the middle pieces of a surface that grows taller (UiKit.Frame).</summary>
        public static void ScaleY(RectTransform rt, float to, float duration, Ease ease = Ease.OutCubic, float delay = 0f)
        {
            ScaleAxis(rt, ChScaleY, to, duration, ease, delay);
        }

        private static void ScaleAxis(RectTransform rt, byte channel, float to, float duration, Ease ease, float delay)
        {
            if (rt == null)
            { return; }
            duration = Moving(duration, delay);
            int i = FindRect(rt, channel);
            Vector3 s = rt.localScale;
            float now = channel == ChScaleX ? s.x : s.y;
            if (i < 0 && delay <= 0f && now == to)
            { return; }
            if (duration <= 0f && delay <= 0f)
            {
                Drop(i);
                rt.localScale = channel == ChScaleX ? new Vector3(to, s.y, 1f) : new Vector3(s.x, to, 1f);
                return;
            }
            i = Slot(i);
            if (i < 0)
            {
                rt.localScale = channel == ChScaleX ? new Vector3(to, s.y, 1f) : new Vector3(s.x, to, 1f);
                return;
            }
            tweens[i].Rect = rt;
            tweens[i].Channel = channel;
            tweens[i].From = new Vector4(now, 0f, 0f, 0f);
            tweens[i].To = new Vector4(to, 0f, 0f, 0f);
            Begin(i, duration, ease, delay, null);
        }

        public static void Pos(RectTransform rt, Vector2 to, float duration, Ease ease = Ease.OutCubic, float delay = 0f, Action onDone = null)
        {
            if (rt == null)
            { return; }
            duration = Moving(duration, delay);
            int i = FindRect(rt, ChPos);
            if (i < 0 && delay <= 0f && rt.anchoredPosition == to)
            {
                Finish(onDone);
                return;
            }
            if (duration <= 0f && delay <= 0f)
            {
                Drop(i);
                rt.anchoredPosition = to;
                Finish(onDone);
                return;
            }
            i = Slot(i);
            if (i < 0)
            {
                rt.anchoredPosition = to;
                Finish(onDone);
                return;
            }
            Vector2 from = rt.anchoredPosition;
            tweens[i].Rect = rt;
            tweens[i].Channel = ChPos;
            tweens[i].From = new Vector4(from.x, from.y, 0f, 0f);
            tweens[i].To = new Vector4(to.x, to.y, 0f, 0f);
            Begin(i, duration, ease, delay, onDone);
        }

        /// <summary>Colour of one graphic through its CanvasRenderer: multiplies the Graphic's own colour, rebuilds no mesh.</summary>
        public static void Tint(CanvasRenderer r, Color to, float duration, Ease ease = Ease.OutCubic, float delay = 0f)
        {
            if (r == null)
            { return; }
            int i = FindRenderer(r);
            // Already that colour and nothing running: no slot, no tween (a button asks for all its parts on every state change).
            if (i < 0 && r.GetColor() == to)
            { return; }
            if (duration <= 0f && delay <= 0f)
            {
                Drop(i);
                r.SetColor(to);
                return;
            }
            i = Slot(i);
            if (i < 0)
            {
                r.SetColor(to);
                return;
            }
            Color from = r.GetColor();
            tweens[i].Renderer = r;
            tweens[i].Channel = ChTint;
            tweens[i].From = new Vector4(from.r, from.g, from.b, from.a);
            tweens[i].To = new Vector4(to.r, to.g, to.b, to.a);
            Begin(i, duration, ease, delay, null);
        }

        /// <summary>
        /// A short sideways "no": swings by up to amplitude px and comes to rest exactly where it started. nudge: the
        /// record of a control that is also scaled about its centre (a UiButton: use button.Shake()), else null.
        /// </summary>
        public static void Shake(RectTransform rt, float amplitude, float duration, Nudge nudge = null)
        {
            if (rt == null || duration <= 0f)
            { return; }
            int i = FindRect(rt, ChShake);
            if (i >= 0 && !ReferenceEquals(tweens[i].Nudge, nudge))
            {
                // The running swing is kept in another record: put it back to rest first, the two must not mix.
                ApplyShake(ref tweens[i], 0f);
                Drop(i);
                i = -1;
            }
            float carried = i >= 0 ? tweens[i].Offset : 0f;
            i = Slot(i);
            if (i < 0)
            { return; }
            tweens[i].Rect = rt;
            tweens[i].Channel = ChShake;
            tweens[i].Nudge = nudge;
            tweens[i].To = new Vector4(amplitude, 0f, 0f, 0f);
            Begin(i, duration, Ease.Linear, 0f, null);
            // Shaken again mid-swing: carry on from where it is instead of jumping back first.
            tweens[i].Offset = carried;
        }

        private static void Begin(int i, float duration, Ease ease, float delay, Action onDone)
        {
            tweens[i].Duration = duration;
            tweens[i].Ease = ease;
            tweens[i].Elapsed = -delay;
            tweens[i].Fresh = true;
            tweens[i].Offset = 0f;
            tweens[i].Done = onDone;
        }

        /// <summary>The end state was applied without a tween (no duration, or no free slot): the owner still hears that it is done.</summary>
        private static void Finish(Action onDone)
        {
            if (onDone != null)
            {
                onDone();
            }
        }

        // ------------------------------------------------------------------ query / stop

        public static bool Running(CanvasGroup g)
        {
            return FindGroup(g) >= 0;
        }

        /// <summary>True while a scale, position or shake tween moves this rect.</summary>
        public static bool Running(RectTransform rt)
        {
            return FindRect(rt, ChScale) >= 0 || FindRect(rt, ChPos) >= 0 || FindRect(rt, ChShake) >= 0 || FindRect(rt, ChScaleX) >= 0 || FindRect(rt, ChScaleY) >= 0;
        }

        public static bool Running(CanvasRenderer r)
        {
            return FindRenderer(r) >= 0;
        }

        /// <summary>
        /// How far a running shake has moved this transform sideways right now (the shake of the transform itself or of
        /// one of its parents), in its parent's units: a tooltip placed against a shaking control takes it off and stays
        /// still (critique round 2, M10). Zero when nothing shakes; shakes are rare, so the loop is short.
        /// </summary>
        public static float ShakeOffset(Transform t)
        {
            float sum = 0f;
            for (int i = 0; i < count; i++)
            {
                if (tweens[i].Channel != ChShake || tweens[i].Rect == null || !t.IsChildOf(tweens[i].Rect))
                { continue; }
                sum += tweens[i].Nudge != null ? tweens[i].Nudge.Shake : tweens[i].Offset;
            }
            return sum;
        }

        /// <summary>Stops where it is (the completion callback is not called).</summary>
        public static void Stop(CanvasGroup g)
        {
            Drop(FindGroup(g));
        }

        /// <summary>Stops scale and position where they are; a shake is put back to rest first.</summary>
        public static void Stop(RectTransform rt)
        {
            Drop(FindRect(rt, ChScale));
            Drop(FindRect(rt, ChScaleX));
            Drop(FindRect(rt, ChScaleY));
            Drop(FindRect(rt, ChPos));
            StopShake(rt);
        }

        /// <summary>Ends a shake with the rect back where it started.</summary>
        public static void StopShake(RectTransform rt)
        {
            int i = FindRect(rt, ChShake);
            if (i < 0)
            { return; }
            ApplyShake(ref tweens[i], 0f);
            Drop(i);
        }

        public static void Stop(CanvasRenderer r)
        {
            Drop(FindRenderer(r));
        }

        /// <summary>Scale set at once, with the same centre rule as ScaleCentred (a button disabled while held down).</summary>
        public static void SnapScaleCentred(RectTransform rt, Nudge nudge, float scale)
        {
            Drop(FindRect(rt, ChScale));
            SetScale(rt, scale, nudge);
        }

        // ------------------------------------------------------------------ run

        public static void Tick()
        {
            float dt = UiTime.Delta;
            int finished = 0;
            int i = 0;
            while (i < count)
            {
                if (!Alive(ref tweens[i]))
                {
                    Drop(i);
                    continue;
                }
                float step = dt;
                if (tweens[i].Fresh)
                {
                    tweens[i].Fresh = false;
                    step = Mathf.Min(step, FirstStep);
                }
                tweens[i].Elapsed += step;
                if (tweens[i].Elapsed < 0f)
                {
                    i++;
                    continue;
                }
                float k = tweens[i].Duration <= 0f ? 1f : Mathf.Clamp01(tweens[i].Elapsed / tweens[i].Duration);
                Apply(ref tweens[i], k);
                if (k < 1f)
                {
                    i++;
                    continue;
                }
                if (tweens[i].Done != null)
                {
                    done[finished++] = tweens[i].Done;
                }
                Drop(i);
            }
            // Called after the loop: a callback may start or stop tweens.
            for (int d = 0; d < finished; d++)
            {
                Action a = done[d];
                done[d] = null;
                a();
            }
        }

        private static bool Alive(ref Tween t)
        {
            switch (t.Channel)
            {
                case ChAlpha:
                    return t.Group != null;
                case ChTint:
                    return t.Renderer != null;
                default:
                    return t.Rect != null;
            }
        }

        private static void Apply(ref Tween t, float k)
        {
            float e = Evaluate(t.Ease, k);
            switch (t.Channel)
            {
                case ChAlpha:
                    t.Group.alpha = Mathf.LerpUnclamped(t.From.x, t.To.x, e);
                    break;
                case ChScale:
                    SetScale(t.Rect, Mathf.LerpUnclamped(t.From.x, t.To.x, e), t.Nudge);
                    break;
                case ChPos:
                    t.Rect.anchoredPosition = new Vector2(Mathf.LerpUnclamped(t.From.x, t.To.x, e), Mathf.LerpUnclamped(t.From.y, t.To.y, e));
                    break;
                case ChTint:
                    t.Renderer.SetColor(new Color(Mathf.LerpUnclamped(t.From.x, t.To.x, e), Mathf.LerpUnclamped(t.From.y, t.To.y, e), Mathf.LerpUnclamped(t.From.z, t.To.z, e), Mathf.LerpUnclamped(t.From.w, t.To.w, e)));
                    break;
                case ChShake:
                    // Two swings, each smaller than the last.
                    ApplyShake(ref t, t.To.x * Mathf.Sin(k * Mathf.PI * 4f) * (1f - k));
                    break;
                case ChScaleX:
                {
                    Vector3 s = t.Rect.localScale;
                    t.Rect.localScale = new Vector3(Mathf.LerpUnclamped(t.From.x, t.To.x, e), s.y, 1f);
                    break;
                }
                case ChScaleY:
                {
                    Vector3 s = t.Rect.localScale;
                    t.Rect.localScale = new Vector3(s.x, Mathf.LerpUnclamped(t.From.x, t.To.x, e), 1f);
                    break;
                }
            }
        }

        private static void ApplyShake(ref Tween t, float offset)
        {
            if (t.Nudge != null)
            {
                t.Nudge.Shake = offset;
                ApplyNudge(t.Rect, t.Nudge);
                return;
            }
            // Relative, so a control moved by its owner in the meantime keeps its new place. Found somewhere else than
            // it was left: the owner re-placed it, and the swing applied so far went with the old position.
            Vector2 p = t.Rect.anchoredPosition;
            if (Moved(p, t.Written))
            {
                t.Offset = 0f;
            }
            p.x += offset - t.Offset;
            t.Rect.anchoredPosition = p;
            t.Written = p;
            t.Offset = offset;
        }

        private static void SetScale(RectTransform rt, float s, Nudge nudge)
        {
            rt.localScale = new Vector3(s, s, 1f);
            if (nudge == null)
            { return; }
            // The pivot is the owner's layout choice (a corner, usually): shift so the middle of the rect stays put.
            Vector2 pivot = rt.pivot;
            Vector2 size = rt.rect.size;
            nudge.Shift = new Vector2((0.5f - pivot.x) * size.x * (1f - s), (0.5f - pivot.y) * size.y * (1f - s));
            ApplyNudge(rt, nudge);
            if (nudge.Hit != null && s > 0.01f)
            {
                // In the rect's own (scaled) units: half of what the scale added or took off, on every side. Positive
                // padding shrinks the area, so a press (s < 1) widens it back to the rest size and the overshoot of the
                // release narrows it back; at rest it is exactly zero.
                float k = (1f - 1f / s) * 0.5f;
                float px = size.x * k;
                float py = size.y * k;
                nudge.Hit.raycastPadding = s == 1f ? Vector4.zero : new Vector4(px, py, px, py);
            }
        }

        /// <summary>
        /// The owner re-placed the rect since it was last written. Not an exact compare: a stretched rect gives its
        /// anchoredPosition back computed from its offsets, a float rounding off what was written, and taking that for a
        /// re-placement keeps the shift added so far, so the rect crept by it on every fast press.
        /// </summary>
        private static bool Moved(Vector2 now, Vector2 written)
        {
            return Mathf.Abs(now.x - written.x) > 0.01f || Mathf.Abs(now.y - written.y) > 0.01f;
        }

        /// <summary>Brings anchoredPosition in line with the record: centre shift plus shake, counted from where the owner put the rect.</summary>
        private static void ApplyNudge(RectTransform rt, Nudge n)
        {
            Vector2 p = rt.anchoredPosition;
            if (Moved(p, n.Written))
            {
                // Not where it was left: the owner re-placed the rect, and what had been added went with the old position.
                n.Applied = Vector2.zero;
            }
            float x = n.Shift.x + n.Shake;
            float y = n.Shift.y;
            if (x == n.Applied.x && y == n.Applied.y)
            { return; }
            p.x += x - n.Applied.x;
            p.y += y - n.Applied.y;
            rt.anchoredPosition = p;
            n.Applied = new Vector2(x, y);
            n.Written = p;
        }

        public static float Evaluate(Ease ease, float t)
        {
            switch (ease)
            {
                case Ease.OutCubic:
                {
                    float u = 1f - t;
                    return 1f - u * u * u;
                }
                case Ease.InCubic:
                    return t * t * t;
                case Ease.InOutCubic:
                {
                    if (t < 0.5f)
                    { return 4f * t * t * t; }
                    float u = -2f * t + 2f;
                    return 1f - u * u * u * 0.5f;
                }
                case Ease.OutBack:
                    return Back(t, 1.70158f);
                case Ease.Release:
                    return Back(t, 3.4f);
                case Ease.Pop:
                    // Peak of Back is s^3 / (s + 1)^2 * 4 / 27 past the end: 0.25 at s = 3.
                    return Back(t, 3f);
                case Ease.Swell:
                    // 0.5 past the end at s = 4.9.
                    return Back(t, 4.9f);
                default:
                    return t;
            }
        }

        private static float Back(float t, float s)
        {
            float u = t - 1f;
            return 1f + (s + 1f) * u * u * u + s * u * u;
        }

        // ------------------------------------------------------------------ slots

        private static int FindGroup(CanvasGroup g)
        {
            for (int i = 0; i < count; i++)
            {
                if (tweens[i].Channel == ChAlpha && ReferenceEquals(tweens[i].Group, g))
                { return i; }
            }
            return -1;
        }

        private static int FindRect(RectTransform rt, byte channel)
        {
            for (int i = 0; i < count; i++)
            {
                if (tweens[i].Channel == channel && ReferenceEquals(tweens[i].Rect, rt))
                { return i; }
            }
            return -1;
        }

        private static int FindRenderer(CanvasRenderer r)
        {
            for (int i = 0; i < count; i++)
            {
                if (tweens[i].Channel == ChTint && ReferenceEquals(tweens[i].Renderer, r))
                { return i; }
            }
            return -1;
        }

        /// <summary>The slot to (re)use: the running tween's own, else a new one; -1 when the array is full.</summary>
        private static int Slot(int existing)
        {
            if (existing >= 0)
            { return existing; }
            if (count >= Capacity)
            { return -1; }
            tweens[count] = default(Tween);
            return count++;
        }

        private static void Drop(int i)
        {
            if (i < 0)
            { return; }
            count--;
            tweens[i] = tweens[count];
            tweens[count] = default(Tween);
        }
    }
}

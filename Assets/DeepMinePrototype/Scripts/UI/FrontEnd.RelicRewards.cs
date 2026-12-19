using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        // The title is the only presentation point. The game has already applied
        // and saved every passive, including retroactive income, on collection.
        private sealed class RelicPresentation
        {
            public readonly List<RelicState> Items = new List<RelicState>(RelicCatalog.Count);
            public readonly List<UiKit.UiButton> Slots = new List<UiKit.UiButton>();
            public readonly List<Image> Unseen = new List<Image>();
            public RectTransform Root, Heading, Body, Controls, Confirm;
            public RectTransform[] MenuItems;
            public CanvasGroup Veil, HeadingAlpha, BodyAlpha, ControlsAlpha;
            public RelicLight Light;
            public Image Hero, Glint;
            public Text Name, Effect, Detail, Position, Origin;
            public int Index;
            public float Y, Elapsed, Turn, Exit;
            public bool Closing, Chimed;
        }

        private RelicPresentation rewards;
        public bool RelicRewardOpen => rewards != null;
        public int RewardIndex => rewards?.Index ?? -1;
        public RectTransform RewardConfirmRect => rewards?.Confirm;
        public RectTransform RewardSlotRect(int index) =>
            rewards != null && (uint)index < (uint)rewards.Slots.Count ? rewards.Slots[index].Rt : null;

        private static Text RewardLine(RectTransform parent, string name, string copy, int size,
            Color ink, float y, float width, float height)
        {
            var label = UiKit.Line(parent, copy, size, ink, TextAnchor.MiddleCenter);
            label.name = name;
            UiKit.Center(label.rectTransform, 0, y, width, height);
            return label;
        }

        private static RectTransform RewardGroup(string name, RectTransform root, out CanvasGroup group)
        {
            var rt = UiKit.Rect(name, root);
            UiKit.Center(rt, 0, 0, 1000, 880);
            group = rt.gameObject.AddComponent<CanvasGroup>();
            return rt;
        }

        private void PresentRelics(RectTransform logo, RectTransform buttons, RectTransform speaker, RectTransform version)
        {
            if (!host.MenuOpen || !w.StageRules) return;
            RelicPresentation r = null;
            foreach (var site in w.Relics)
            {
                if (site == null || !site.Owned || site.PendingOrder <= 0) continue;
                r ??= new RelicPresentation();
                r.Items.Add(site);
            }
            if (r == null) return;
            r.Items.Sort((a,b) => a.PendingOrder != b.PendingOrder ?
                a.PendingOrder.CompareTo(b.PendingOrder) : a.Id.CompareTo(b.Id));
            rewards = r;
            r.MenuItems = new[] { logo, buttons, speaker, version };
            foreach (var item in r.MenuItems) item.gameObject.SetActive(false);
            menuGroup.interactable = false;
            menuGroup.blocksRaycasts = false;
            int count = r.Items.Count;
            r.Y = count == 1 ? 56 : count <= 10 ? 100 : 136;
            r.Root = UiKit.Rect("Relic rewards", layer);
            UiKit.Stretch(r.Root, 0, 0, 0, 0);
            UiKit.OwnCanvas(r.Root, true);
            r.Veil = r.Root.gameObject.AddComponent<CanvasGroup>();
            var curtain = UiKit.Flat("Title shade", r.Root, new Color32(13, 12, 31, 202));
            UiKit.Stretch(curtain.rectTransform, 0, 0, 0, 0);
            curtain.raycastTarget = true;

            var glow = UiKit.Rect("Mineral light", r.Root);
            UiKit.Center(glow, 0, r.Y, 1280, 1100);
            glow.gameObject.AddComponent<CanvasRenderer>();
            r.Light = glow.gameObject.AddComponent<RelicLight>();
            r.Light.raycastTarget = false;
            r.Heading = RewardGroup("Award heading", r.Root, out r.HeadingAlpha);
            string title = loc.T("relic.reward.title");
            var heading = RewardLine(r.Heading, "RewardTitle", title, 48,
                new Color32(255,223,143,255), 0, 820, 76);
            var shadow = heading.gameObject.AddComponent<Shadow>();
            shadow.effectDistance = new Vector2(0,-5);
            shadow.effectColor = new Color32(96,42,24,255);
            float wing = Mathf.Ceil(heading.preferredWidth*.5f) + 28;
            for (int side=-1; side<=1; side+=2)
            {
                var rule = UiKit.Flat("Gilt rule", r.Heading, new Color32(225,154,75,205));
                rule.raycastTarget = false;
                UiKit.Center(rule.rectTransform,side*(wing+50),0,100,3);
                var star = UiKit.Icon(r.Heading,UiKit.Ic("relic_glint"),32,Color.white);
                UiKit.Center(star.rectTransform,side*wing,0,32,32);
            }
            r.Body = RewardGroup("Relic details", r.Root, out r.BodyAlpha);
            r.Origin = RewardLine(r.Body,"RewardOrigin","",Theme.F18,Theme.Mid, -151, 800, 36);
            r.Name = RewardLine(r.Body,"RewardName","",36,Theme.Bone,-200,940,54);
            r.Effect = RewardLine(r.Body,"RewardEffect","",24,Theme.Positive,-254,1000,52);
            r.Detail = RewardLine(r.Body,"RewardDetail","",20,Theme.Bone,-301,970,44);

            r.Hero = UiKit.Icon(r.Root, RelicSprite(r.Items[0].Id), 240, Color.white);
            r.Hero.name = "RewardHero";
            UiKit.Center(r.Hero.rectTransform, 0, r.Y, 240, 240);
            r.Glint = UiKit.Icon(r.Root, UiKit.Ic("relic_glint"), 64, Color.white);
            UiKit.Center(r.Glint.rectTransform, 82, r.Y+76, 64, 64);
            r.Controls = RewardGroup("Reward choices", r.Root, out r.ControlsAlpha);
            if (count > 1) BuildRewardTray(r);
            var ok = UiKit.Button(r.Controls, UiKit.Ic("check"),
                loc.T(count == 1 ? "relic.reward.ok" : "relic.reward.all"),
                Theme.F24, ButtonKind.Primary, AcknowledgeRewards, false);
            r.Confirm = ok.Rt;
            r.Confirm.name = "Confirm relics";
            UiKit.Center(r.Confirm, 0, count == 1 ? -352 : count<=10 ? -378 : -394, 252,64);
            SelectReward(0, false);
            TickRelicPresentation(0);
        }

        private void BuildRewardTray(RelicPresentation r)
        {
            int count = r.Items.Count, columns = count <= 10 ? count : (count+1)/2;
            r.Position = RewardLine(r.Controls,"RewardPosition","",20,Theme.Bone, r.Y+172,200,32);
            for (int i=0; i<count; ++i)
            {
                int index = i;
                int row = i / columns;
                int rowSize = Mathf.Min(columns,count-row*columns);
                var b = UiKit.Blank(r.Controls,ButtonKind.Secondary,() => SelectReward(index,true),false);
                b.Rt.name = "Reward slot " + i;
                b.SetSelectedColors(Theme.Amber,UiKit.ActionInk);
                UiKit.Center(b.Rt, (i%columns-(rowSize-1)*.5f)*72, r.Y-380-row*70,64, 64);
                var icon = UiKit.Icon(b.Rt,RelicSprite(r.Items[i].Id),48,Color.white);
                UiKit.Center(icon.rectTransform,0,0,48,48);
                var dot = UiKit.Icon(b.Rt,UiKit.Ic("relic_glint"),24,Color.white);
                UiKit.Center(dot.rectTransform,23,23,24,24);
                r.Slots.Add(b);
                r.Unseen.Add(dot);
            }
            for(int side=-1;side<=1;side+=2)
            {
                int dir = side;
                var b = UiKit.Blank(r.Controls,ButtonKind.Secondary,()=>MoveReward(dir),false);
                b.Rt.name = side<0 ? "Previous relic" : "Next relic";
                UiKit.Center(b.Rt,side*259,r.Y,64,64);
                var arrow = UiKit.Icon(b.Rt,UiKit.Ic("chevron_right"),32,UiKit.ActionInk);
                UiKit.Center(arrow.rectTransform,0,0,32,32);
                if (side<0) arrow.rectTransform.localScale = new Vector3(-1,1,1);
            }
        }

        private void SelectReward(int index, bool turn)
        {
            var r = rewards;
            if (r == null || r.Closing || (turn && r.Index == index)) return;
            r.Index = index;
            var item = r.Items[index];
            int id = item.Id, grade = RelicCatalog.Grade(id);
            r.Light.Tint = RelicColors[grade];
            r.Hero.sprite = RelicSprite(id);
            r.Name.text = RelicCatalog.Name(id, RelicLanguage);
            string meters = (-item.Y * WorldConstants.CellSize).ToString("0.##", CultureInfo.InvariantCulture) + UiFmt.Nb + "m";
            r.Origin.text = loc.T("relic.grade"+grade) + "   ·   " + loc.F("relic.depth", meters);
            r.Origin.color = Color.Lerp(RelicColors[grade], Color.white, .38f);
            r.Effect.text = RelicCatalog.Effect(id, RelicLanguage);
            r.Detail.text = RewardBenefit(item);
            if (r.Position != null) r.Position.text = (index+1) + " / " + r.Items.Count;
            for (int i=0; i<r.Slots.Count; ++i)
                r.Slots[i].SetSelected(i == index, true);
            if (r.Unseen.Count>0) r.Unseen[index].enabled=false;
            if (!turn) { r.Turn = 1f; return; }
            r.Elapsed = Mathf.Max(r.Elapsed, .6f);
            r.Turn = 0;
            MineAudio.Cue("paper");
        }

        private string RewardBenefit(RelicState item)
        {
            int id = item.Id;
            // Effects are permanent. An unmet requirement only postpones the relevant part.
            if (id == RelicCatalog.Glass && !w.AutoDynamiteUnlocked)
                return DigText("대기 시간 감소는 자동 투척 해금 후 적용", "Cooldown reduction starts when auto throw unlocks",
                    "投下間隔の短縮は自動投下の解放後に発動");
            string condition = PendingRelicBonus(id);
            if (condition != null) return condition;

            if (id == RelicCatalog.Heart && System.Numerics.BigInteger.TryParse(item.ValueAfter, out var extra) && extra > 0)
                return DigText("획득 시 추가 정산  ", "Paid on pickup  ", "入手時の追加収入  ") + "+" + UiFmt.Money(extra);
            if (id == RelicCatalog.Feather || id == RelicCatalog.Pinwheel)
                return DigText("짐을 실으면 이동 속도  +25%", "Speed when loaded  +25%", "荷物運搬時の移動速度  +25%");
            if (id == RelicCatalog.Honey)
                return DigText("단단한 암석의 추가 시간  −35%", "Hard rock delay  −35%", "硬岩の追加時間  −35%");

            return RelicDelta(item) ?? loc.T("relic.active");
        }

        // The mine notice, collection and title presentation all read the
        // same snapshot, even if another upgrade happened in the meantime.
        private string RelicDelta(RelicState item)
        {
            int id = item.Id;
            if (id == RelicCatalog.Heart && System.Numerics.BigInteger.TryParse(item.ValueAfter, out var extra) && extra > 0)
                return "+" + UiFmt.Money(extra);
            var locale = CultureInfo.InvariantCulture;
            if (id != RelicCatalog.Heart && decimal.TryParse(item.ValueBefore, NumberStyles.Number, locale, out var a)
                && decimal.TryParse(item.ValueAfter, NumberStyles.Number, locale, out var b) && a != b)
            {
                string unit = id switch
                {
                    RelicCatalog.Strap or RelicCatalog.Satchel => " kg",
                    RelicCatalog.Wheel or RelicCatalog.Hook => " m/s",
                    RelicCatalog.Hammer => loc.T("unit.per_sec"),
                    RelicCatalog.Glass or RelicCatalog.Bell => " " + loc.T("unit.sec"),
                    RelicCatalog.Compass or RelicCatalog.Star => " cm",
                    RelicCatalog.Ember => " m",
                    RelicCatalog.Seal => DigText("회", "", "回"),
                    _ => ""
                };
                // Show the change in sale price relative to the old rate, not the
                // contract's internal permille or a hypothetical wallet payment.
                if (id == RelicCatalog.Scales && a > 0)
                    return "100%  →  " + (b / a * 100).ToString("0.##", locale) + "%";
                return a.ToString("0.##",locale) + unit + "  →  " + b.ToString("0.##",locale) + unit;
            }
            return null;
        }

        public void MoveReward(int step)
        {
            var r = rewards;
            if (r == null || r.Closing || r.Items.Count < 2) return;
            int n=r.Items.Count;
            SelectReward((r.Index + step%n + n)%n, true);
        }

        internal void RewardInput(bool cancel)
        {
            var r = rewards;
            if (r == null || r.Closing) return;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            if (cancel || pad?.buttonEast.wasPressedThisFrame == true) { AcknowledgeRewards(); return; }
            if (kb?.leftArrowKey.wasPressedThisFrame == true || pad?.dpad.left.wasPressedThisFrame == true) MoveReward(-1);
            else if (kb?.rightArrowKey.wasPressedThisFrame == true || pad?.dpad.right.wasPressedThisFrame == true) MoveReward(1);
            else if (kb?.enterKey.wasPressedThisFrame == true || kb?.spaceKey.wasPressedThisFrame == true ||
                kb?.numpadEnterKey.wasPressedThisFrame == true || pad?.buttonSouth.wasPressedThisFrame == true)
            {
                if (r.Elapsed < .55f && !DeviceSettings.ReduceMotion) r.Elapsed = .6f;
                else AcknowledgeRewards();
            }
        }

        public void AcknowledgeRewards()
        {
            var r = rewards;
            if (r == null || r.Closing) return;
            r.Closing = true;
            r.ControlsAlpha.interactable = false;
            w.AcknowledgeRelics();
            if (host is GameBootstrap boot) boot.SaveGame(true);
            else host.SaveGame();
            MineAudio.Cue("back");
        }

        private void RemoveRelicPresentation()
        {
            var r = rewards;
            if (r == null) return;
            rewards = null;
            foreach (var item in r.MenuItems)
                if (item != null) item.gameObject.SetActive(true);
            if (menuGroup != null) menuGroup.interactable = menuGroup.blocksRaycasts = true;
            r.Root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(r.Root.gameObject);
        }

        private static float RevealPhase(float seconds, float start, float duration)
        {
            float f = Mathf.Clamp01((seconds-start)/duration);
            return f*f*(3-2*f);
        }

        private void TickRelicPresentation(float dt)
        {
            var r = rewards;
            bool reduced = DeviceSettings.ReduceMotion;
            if (r.Closing)
            {
                r.Exit += dt;
                r.Veil.alpha = 1-RevealPhase(r.Exit,0,reduced ? .06f : .16f);
                if (r.Veil.alpha <= 0) RemoveRelicPresentation();
                return;
            }
            r.Elapsed += dt;
            r.Turn += dt;
            if (!r.Chimed && r.Elapsed >= .17f)
            {
                r.Chimed = true;
                MineAudio.Cue("relic");
            }

            float t = reduced ? .6f : r.Elapsed;
            float turn = reduced ? 1 : RevealPhase(r.Turn,0,.14f);
            float arrival = RevealPhase(t,.06f,.29f);
            float settle = RevealPhase(t,.35f,.15f);
            float details = RevealPhase(t,.25f,.27f);
            float controls = RevealPhase(t,.34f,.21f);
            r.Veil.alpha = RevealPhase(r.Elapsed,0,reduced ? .08f : .15f);
            r.HeadingAlpha.alpha = RevealPhase(t,0,.23f);
            r.Heading.anchoredPosition = new Vector2(0, r.Y+228 + 18*(1-r.HeadingAlpha.alpha));
            r.BodyAlpha.alpha = details*(.42f+.58f*turn);
            r.Body.anchoredPosition = new Vector2(0,r.Y-15*(1-details)-5*(1-turn));
            r.ControlsAlpha.alpha = controls;
            r.ControlsAlpha.interactable = controls>.7f;
            r.Hero.rectTransform.anchoredPosition = new Vector2(0,r.Y-76*(1-arrival)+9*(arrival-settle));
            float scale = (.58f+.49f*arrival-.07f*settle)*(.90f+.10f*turn);
            r.Hero.rectTransform.localScale = Vector3.one*scale;
            r.Hero.color = new Color(1,1,1,RevealPhase(t,.05f,.18f)*(.6f+.4f*turn));
            float shine = reduced ? 0 : RevealPhase(t,.3f,.11f)*(1-RevealPhase(t,.44f,.34f));
            r.Glint.color = new Color(1,1,1,shine);
            r.Glint.rectTransform.localScale = Vector3.one*(.5f+shine*.65f);
            r.Light.Animate(t, reduced);
        }
    }
}

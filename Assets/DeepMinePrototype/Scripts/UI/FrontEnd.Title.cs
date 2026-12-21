using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private readonly List<TitleAction> titleActions = new List<TitleAction>(7);
        private RectTransform titleScenery, titleStand, titleLogo, titleFocus;
        private readonly RectTransform[] titlePosts = new RectTransform[2];
        private Vector2 titleSize;
        private int titleLanguage, titleQuit, titleIndex, titleReturn, titleGuard;
        private Selectable[] titleModal;
        private bool titleKeys;

        private void BuildTitle()
        {
            titleScenery = UiKit.Rect("Valley", menuRoot);
            UiKit.Stretch(titleScenery,0,0,0,0);
            var scene = MineArt.SurfaceView(titleScenery);
            AddTitleLamp(scene);
            AmbientCrew.Title(scene, host);
            titleLogo = MineArt.Title(menuRoot).rectTransform;

            // The award presentation hides these four roots as a unit.
            var controls = UiKit.Rect("Switchboard",menuRoot);
            UiKit.Stretch(controls,0,0,0,0);
            bool saved = host.HasSave;
            titleStand = UiKit.Rect("Mine entrance",controls);
            for (int i=0;i<2;++i)
            {
                var post = UiKit.Icon(titleStand,MineArt.SignPost(),56,Color.white);
                post.type = Image.Type.Sliced;
                post.pixelsPerUnitMultiplier = .25f;
                titlePosts[i] = post.rectTransform;
            }
            if (saved) TitleImage(titleStand,MineArt.SignFixture(true),0,-144,160,32);
            else TitleImage(titleStand,MineArt.SignFixture(false),0,-88,304,96);
            BuildEntrance(saved);
            if (saved)
            {
                var fresh = TitleButton(titleStand, "NewGame", AskRestart);
                UiKit.Center((RectTransform)fresh.transform,0,-180,216,56);
                TitleLink(fresh,loc.T("front.new_game"),24,loc.Current == Language.Japanese ? null : UiKit.Ic("plus"),
                    plate: MineArt.SignPlaque(true));
            }

            titleQuit = titleActions.Count;
            var quit = TitleButton(controls,"Quit",host.QuitGame);
            UiKit.Place((RectTransform)quit.transform,Vector2.right,Vector2.right,Vector2.right,
                new Vector2(-32,24),new Vector2(180,56));
            TitleLink(quit,loc.T("front.quit"),24,UiKit.Ic("exit"));

            var shade = UiKit.Icon(controls,MineArt.TitleShade(),128,Color.white);
            UiKit.Place(shade.rectTransform,Vector2.one,Vector2.one,Vector2.one,Vector2.zero,new Vector2(576,128));
            var languages = UiKit.Rect("Languages",controls);
            UiKit.Place(languages,Vector2.one,Vector2.one,Vector2.one,new Vector2(-122,-28),new Vector2(360,56));
            void LanguageLink(int n, Language lang, string label)
            {
                var choice = TitleButton(languages,label,() =>
                {
                    bool keepFocus = titleKeys;
                    SwitchLanguage(lang);
                    // Switching languages rebuilds the entire HUD synchronously.
                    if (keepFocus && host is GameBootstrap boot && boot.Hud.Front is FrontEnd next &&
                        next.menuRoot != null) next.FocusTitle(next.titleLanguage);
                });
                var rt = (RectTransform)choice.transform;
                UiKit.TopLeft(rt,n*120+4,0,112,56);
                bool current = loc.Current == lang;
                TitleLink(choice,label,20,null,current);
                if (!current) return;
                titleLanguage = titleActions.Count-1;
                var rule = UiKit.Flat("Selected language",rt,UiKit.ActionInk);
                rule.raycastTarget = false;
                UiKit.Center(rule.rectTransform,0,-15,60,4);
            }
            LanguageLink(0,Language.English,"English");
            LanguageLink(1,Language.Korean,"한국어");
            LanguageLink(2,Language.Japanese,"日本語");
            var divider = UiKit.Flat("Separator",languages,new Color32(202,169,181,135));
            divider.raycastTarget = false;
            UiKit.Center(divider.rectTransform,191,0,2,28);
            var sound = TitleButton(menuRoot,"Audio",ToggleMenuAudio);
            MenuAudioButton = (RectTransform)sound.transform;
            UiKit.Place(MenuAudioButton,Vector2.one,Vector2.one,Vector2.one,new Vector2(-32,-28),new Vector2(60,56));
            TitleLink(sound,"",24,UiKit.Ic("speaker"));
            titleGuard = Time.frameCount;
            LayoutTitle();
        }

        private void LayoutTitle()
        {
            titleSize = hud.LogicalSize;
            float h = titleSize.y;
            // SurfaceView covers its parent. At very wide ratios move the whole
            // painting, including workers and lamp, so the platform stays visible.
            float pixel = Mathf.Max(titleSize.x / 480f,h / 270f);
            float floor = 77f * pixel;
            // Leave the lower commands on the rock below the nine-dot rail.
            float lift = Mathf.Max(0, floor + 9f*pixel + 84f - h*.5f);
            titleScenery.anchoredPosition = Vector2.up * Mathf.Round(lift);
            float y = Mathf.Round(.05f*h);
            UiKit.Center(titleLogo,0,Mathf.Round(.245f*h),880,176);
            UiKit.Center(titleStand,0,-y,432,120);
            float length = Mathf.Round(floor-lift-y)+4;
            for (int i=0;i<2;++i)
                UiKit.Center(titlePosts[i],i==0 ? -136 : 136,-length*.5f,56,length);
        }

        private TitleAction TitleButton(Transform parent,string name,Action click)
        {
            var hit = UiKit.Flat(name,parent,Color.clear);
            hit.raycastTarget = true;
            var action = hit.gameObject.AddComponent<TitleAction>();
            action.navigation = new Navigation { mode = Navigation.Mode.None };
            action.transition = Selectable.Transition.None;
            action.targetGraphic = hit;
            action.PointerMoved = TitlePointer;
            action.onClick.AddListener(() =>
            {
                if (MenuAudioOpen || ConfirmOpen || !host.MenuOpen) return;
                click();
                MineAudio.Cue("click");
            });
            titleActions.Add(action);
            return action;
        }

        private static Image TitleImage(Transform parent,Sprite sprite,float x,float y,float w,float h)
        {
            var image = UiKit.Icon(parent,sprite,h,Color.white);
            UiKit.Center(image.rectTransform,x,y,w,h);
            return image;
        }

        private static void TitleLink(TitleAction button,string text,int size,Sprite icon,bool? selected=null,Sprite plate=null)
        {
            var rt = (RectTransform)button.transform;
            var face = button.image;
            face.sprite = plate != null ? plate : MineArt.ActionFace(selected);
            face.type = plate != null ? Image.Type.Simple : Image.Type.Sliced;
            face.pixelsPerUnitMultiplier = .5f;
            face.color = Color.white;
            // The reflection sits behind the lettering so it cannot wash out the ink.
            var hover = UiKit.Flat("Highlight",rt,new Color32(255,255,255,76));
            hover.raycastTarget = false;
            UiKit.Stretch(hover.rectTransform,4,6,4,4);
            hover.gameObject.SetActive(false);
            var label = UiKit.Line(rt,text,size,UiKit.ActionInk,TextAnchor.MiddleCenter);
            float width = Mathf.Ceil(label.preferredWidth);
            float glyph = text.Length == 0 ? 36 : 24;
            UiKit.Center(label.rectTransform,icon != null ? 17 : 0,selected == true ? 4 : 2,width+4,42);
            if (icon != null) TitleImage(rt,icon,text.Length==0 ? 0 : -width*.5f-5,2,glyph,glyph);
            button.Paint = (hot,down) =>
            {
                hover.gameObject.SetActive(hot && !down);
                face.color = down ? new Color32(220,222,230,255) : Color.white;
            };
        }

        private void BuildEntrance(bool saved)
        {
            var action = TitleButton(titleStand,saved ? "Continue" : "NewGame",EnterGame);
            var root = (RectTransform)action.transform;
            // All of the save information belongs to the continue target.
            UiKit.Center(root,0,saved ? -38 : 0,432,saved ? 196 : 120);
            var face = TitleImage(root,MineArt.DirectionSign(false),0,saved ? 38 : 0,432,120);
            var plate = face.rectTransform;
            TitleImage(plate,UiKit.Ic("pickaxe"),-152,4,64,64);
            var label = UiKit.Bold(plate,loc.T(saved ? "front.continue" : "front.new_game"),
                36,UiKit.ActionInk,TextAnchor.MiddleCenter);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Center(label.rectTransform,0,5,236,66);
            if (saved)
            {
                var record = TitleImage(root,MineArt.SignPlaque(false),0,-66,384,64);
                record.name = "Mine record";
                string value = UiFmt.Money(w.Wallet.BalanceCents);
                TitleStat(record.transform,MeMark.Ui,UiFmt.Length(w.MaxMinedDepthCells*WorldConstants.CellSize),-112,Theme.Bone);
                TitleStat(record.transform,UiKit.Ic("coin"),value,14,Theme.Amber,88);
                TitleStat(record.transform,UiKit.Ic("crew"),w.Crew.Count.ToString(),126,Theme.Bone);
            }
            else
            {
                var goal = TitleImage(root, MineArt.SignPlaque(false), 0, -102, 384, 64);
                goal.name = "Oil destination";
                FieldText(goal.transform, DigText("1,000 m 유전에 송유관을 잇자!",
                    "Pipe oil up from 1,000 m!", "地下1,000 mの油田に送油管を！"),
                    30, 10, 324, 44, Theme.F18, Theme.Amber, TextAnchor.MiddleCenter);
            }
            action.Paint = (hot,down) =>
            {
                face.sprite = MineArt.DirectionSign(hot);
                face.color = down ? new Color32(248,200,162,255) : Color.white;
                plate.anchoredPosition = new Vector2(0,(saved ? 38 : 0)-(down && !DeviceSettings.ReduceMotion ? 4 : 0));
            };
        }

        private static void TitleStat(Transform parent,Sprite icon,string value,float x,Color color,float maxWidth=float.PositiveInfinity)
        {
            var amount = UiKit.Line(parent,value,20,color,TextAnchor.MiddleCenter);
            while (amount.fontSize>14 && amount.preferredWidth>maxWidth) amount.fontSize--;
            float width = Mathf.Ceil(amount.preferredWidth);
            TitleImage(parent,icon,x-width*.5f-4,2,24,24);
            UiKit.Center(amount.rectTransform,x+16,3,width+4,40);
        }

        // The game owns keyboard input. Avoid selecting a Unity Button as well:
        // one Enter must not also submit a newly opened confirmation dialog.
        private void ClearTitle()
        {
            titleActions.Clear();
            titleModal = null;
            titleFocus = titleScenery = titleLogo = titleStand = null;
            titleKeys = false;
            titleIndex = 0;
        }

        private void TitlePointer()
        {
            if (!titleKeys) return;
            if (titleFocus != null) titleFocus.gameObject.SetActive(false);
            if (titleModal == null) titleActions[titleIndex].Focus(false);
            titleKeys = false;
        }

        private void TitleModal(RectTransform panel)
        {
            bool restoreKeys = titleKeys;
            if (panel != null) titleReturn = titleKeys ? titleIndex : 0;
            TitlePointer();
            titleGuard = Time.frameCount;
            titleModal = panel == null ? null : panel.GetComponentsInChildren<Selectable>();
            if (panel == null && titleFocus != null) titleFocus.SetParent(menuRoot,false);
            // Cancel is first in a restart dialog. Never default to erasing a mine.
            if (restoreKeys) FocusTitle(panel != null ? 0 : titleReturn);
        }

        private void FocusTitle(int index)
        {
            if (!titleKeys)
                foreach (var action in titleActions) action.ClearHover();
            TitlePointer();
            titleIndex = index;
            titleKeys = true;
            Selectable control = titleModal != null ? titleModal[index] : titleActions[index];
            if (control is TitleAction sign) sign.Focus(true);
            if (titleFocus == null)
            {
                titleFocus = UiKit.Rect("Keyboard focus",control.transform);
                // Confirmation buttons lay out an icon, keycap and label horizontally.
                // The focus brackets must not participate in that layout.
                titleFocus.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                foreach (var anchor in new[] { Vector2.zero,Vector2.right,Vector2.up,Vector2.one })
                foreach (var size in new[] { new Vector2(16,4), new Vector2(4,16) })
                {
                    var corner = UiKit.Flat("Corner",titleFocus,new Color32(255,242,159,255));
                    corner.raycastTarget = false;
                    UiKit.Place(corner.rectTransform,anchor,anchor,anchor,Vector2.zero,size);
                }
            }
            else titleFocus.SetParent(control.transform,false);
            UiKit.Stretch(titleFocus,-4,-4,-4,-4);
            titleFocus.gameObject.SetActive(true);
        }

        internal void NavigateTitle(int dx,int dy,int tab,bool submit)
        {
            if (!host.MenuOpen || menuRoot == null || titleGuard == Time.frameCount) return;
            if (confirm == null && ConfirmOpen) return;
            int n = titleModal?.Length ?? titleActions.Count;
            if (n == 0) return;
            int current = titleKeys ? titleIndex : 0;
            Selectable control = titleModal != null ? titleModal[current] : titleActions[current];
            if (submit)
            {
                if (control is Button button && button.IsActive() && button.IsInteractable())
                {
                    FocusTitle(current);
                    button.onClick.Invoke();
                }
                return;
            }
            if (tab != 0)
            {
                FocusTitle(titleKeys ? (current+tab+n)%n : tab > 0 ? 0 : n-1);
                return;
            }
            if (dx == 0 && dy == 0) return;
            if (titleModal != null)
            {
                if (dx != 0 && control is Slider slider)
                {
                    slider.value += 5*dx;
                    FocusTitle(current);
                }
                else FocusTitle(Mathf.Clamp(current+(dy!=0 ? dy : dx),0,n-1));
                return;
            }
            // Primary, optional restart, exit, then the row of languages and sound.
            int top = titleQuit+1;
            int next = current;
            if (dy < 0) next = current == 0 ? titleLanguage : current < top ? current-1 : current;
            else if (dy > 0) next = current >= top ? 0 : Mathf.Min(titleQuit,current+1);
            else if (current >= top) next = Mathf.Clamp(current+dx,top,n-1);
            else if (current == titleQuit && dx < 0) next--;
            else if (current < titleQuit && dx > 0) next = titleQuit;
            FocusTitle(next);
        }

        private void TickTitle()
        {
            if (titleSize != hud.LogicalSize) LayoutTitle();
            if (!host.MenuOpen) return;
            if (titleKeys && Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 1f)
                TitlePointer();
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            int dx = kb?.leftArrowKey.wasPressedThisFrame == true || pad?.dpad.left.wasPressedThisFrame == true ? -1 :
                kb?.rightArrowKey.wasPressedThisFrame == true || pad?.dpad.right.wasPressedThisFrame == true ? 1 : 0;
            int dy = kb?.upArrowKey.wasPressedThisFrame == true || pad?.dpad.up.wasPressedThisFrame == true ? -1 :
                kb?.downArrowKey.wasPressedThisFrame == true || pad?.dpad.down.wasPressedThisFrame == true ? 1 : 0;
            int tab = kb?.tabKey.wasPressedThisFrame == true ? (kb.shiftKey.isPressed ? -1 : 1) : 0;
            bool submit = kb?.enterKey.wasPressedThisFrame == true || kb?.numpadEnterKey.wasPressedThisFrame == true ||
                kb?.spaceKey.wasPressedThisFrame == true || pad?.buttonSouth.wasPressedThisFrame == true;
            NavigateTitle(dx,dy,tab,submit);
        }
    }
}

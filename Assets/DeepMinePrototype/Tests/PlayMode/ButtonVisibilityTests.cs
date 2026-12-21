using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    // Sample the actual centre texel. Names and Image.color alone miss two
    // common regressions: a dark sprite under a white tint, and invisible ink.
    public sealed class ButtonVisibilityTests
    {
        private GameObject root;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Button visibility", typeof(RectTransform), typeof(Canvas));
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(root);

        private static Color Surface(UiKit.UiButton button, int fromBottom = -1)
            => Pixel(button.Bg, -1, fromBottom);

        private static Color Pixel(UnityEngine.UI.Image image, int x, int y)
        {
            var source = image.sprite.texture;
            var target = RenderTexture.GetTemporary(source.width,source.height,0,
                RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            var pixel = new Texture2D(1,1,TextureFormat.RGBA32,false);
            try
            {
                Graphics.CopyTexture(source, target);
                RenderTexture.active = target;
                pixel.ReadPixels(new Rect(x < 0 ? source.width/2 : x, y < 0 ? source.height/2 : y,1,1),0,0,false);
                return pixel.GetPixel(0,0) * image.color * image.canvasRenderer.GetColor();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixel);
            }
        }

        private static float Contrast(Color a, Color b)
        {
            a = a.linear;
            b = b.linear;
            float x = .2126f*a.r + .7152f*a.g + .0722f*a.b;
            float y = .2126f*b.r + .7152f*b.g + .0722f*b.b;
            return (Mathf.Max(x,y)+.05f)/(Mathf.Min(x,y)+.05f);
        }

        private static Color Read(UiKit.UiButton b)
        {
            b.Snap();
            var surface = Surface(b);
            var ink = b.Label.color * b.Label.canvasRenderer.GetColor();
            Assert.That(surface.a, Is.GreaterThan(.99f));
            Assert.That(ink.a, Is.GreaterThan(.99f));
            Assert.That(Contrast(surface,ink), Is.GreaterThanOrEqualTo(4.5f), b.Kind+" label");
            return surface;
        }

        [Test]
        public void AllRolesStayBrightUntilDisabled([Values] ButtonKind kind)
        {
            var b = UiKit.Button(root.transform,null,"강화",20,kind,()=>{});
            var panel = new Color32(43,29,48,255);
            var normal = Read(b);
            b.Fx.Hover = true;
            var over = Read(b);
            Assert.Greater(over.linear.g,normal.linear.g);
            b.Fx.Down = true;
            var pressed = Read(b);
            Assert.Less(pressed.linear.g,over.linear.g);
            b.SetInteractable(false);
            var off = Read(b);
            b.Fx.Hover = b.Fx.Down = false;
            Assert.AreEqual(off, Read(b), "Disabled button brightened under the pointer");
            foreach (Color face in new[] { normal,over,pressed })
            {
                Assert.GreaterOrEqual(Contrast(face, panel),3f);
                Assert.GreaterOrEqual(Contrast(face, off),3f);
            }
            b.SetInteractable(true);
            Assert.AreEqual(normal,Read(b));
        }

        [Test]
        public void PopupEdgesStayVisibleOnEverySideWithoutBrighteningHudPlates()
        {
            var window = MineArt.WindowPlate(root.transform);
            var panel = Pixel(window,-1,-1);
            int max = window.sprite.texture.width-1;
            foreach (int i in new[] {1,max-1})
                Assert.GreaterOrEqual(Contrast(panel,Pixel(window,i,-1)),3f);
            Assert.GreaterOrEqual(Contrast(panel,Pixel(window,-1,max-1)),3f);
            Assert.GreaterOrEqual(Contrast(panel,Pixel(window,-1,2)),3f);
            Assert.AreNotSame(window.sprite,MineArt.ShiftPlate(root.transform,true).sprite);
        }

        [Test]
        public void WindowKeepsTwoVisibleRimPixelsAndReadableText()
        {
            var window = MineArt.WindowPlate(root.transform, 78);
            var face = Pixel(window,-1,-1);
            int last = window.sprite.texture.width - 1;
            foreach (int i in new[] {1,2,last-2,last-1})
            {
                Assert.GreaterOrEqual(Contrast(face,Pixel(window,i,-1)),3f,"Vertical rail");
                Assert.GreaterOrEqual(Contrast(face,Pixel(window,-1,i)),3f,"Horizontal rail");
            }
            var band = root.transform.Find("Window heading").GetComponent<UnityEngine.UI.Image>();
            Assert.False(band.raycastTarget);
            Assert.False(band.transform.Find("Seam").GetComponent<UnityEngine.UI.Image>().raycastTarget);
            // The title is recessed. Its text and the weakest body captions need
            // their own contrast checks independent of the outer rim.
            Assert.Less(band.color.linear.g,face.linear.g);
            foreach (var ink in new[] {Theme.Bone,Theme.Mid,Theme.Low,Theme.Amber,Theme.Positive,Theme.Info})
            {
                Assert.GreaterOrEqual(Contrast(face,ink),4.5f);
                Assert.GreaterOrEqual(Contrast(band.color,ink),4.5f);
            }
        }

        [Test]
        public void ListCardsKeepSelectionDistinctFromExecutionAndFromHover()
        {
            var b = UiKit.Button(root.transform,null,"인부",20,ButtonKind.Light,()=>{});
            Color execute = Read(b);
            foreach (bool selected in new[] {false,true})
            {
                b.SetCardSelected(selected);
                foreach (int state in new[] {0,1,2})
                {
                    b.Fx.Hover = state != 0;
                    b.Fx.Down = state == 2;
                    var face = Read(b);
                    Assert.GreaterOrEqual(Contrast(face,UiKit.ActionDetail),4.5f);
                    Assert.GreaterOrEqual(Contrast(face,UiKit.ActionGain),4.5f);
                    if (state == 0)
                        Assert.GreaterOrEqual(Contrast(execute,face),1.5f,"Action vs large resting card");
                    var side = Pixel(b.Bg,3,-1);
                    if (selected) Assert.GreaterOrEqual(Contrast(face,side),3f,"Selected rail");
                    else Assert.AreEqual(face,side,"Hover must not select a card");
                }
                b.Fx.Hover = b.Fx.Down = false;
            }
            var check = b.Rt.Find("Selected card mark").GetComponent<UnityEngine.UI.Image>();
            Assert.IsTrue(check.enabled);
            Assert.False(check.raycastTarget);
            Assert.GreaterOrEqual(Contrast(Pixel(check,4,4),Pixel(check,4,8)),4.5f);
            b.SetInteractable(false);
            var off = Read(b);
            Assert.False(check.enabled);
            Assert.GreaterOrEqual(Contrast(off,Surface(b,3)),3f);
            b.Fx.Hover = true;
            Assert.AreEqual(off,Read(b));
            b.Fx.Hover = false;
            b.SetInteractable(true);
            b.SetSelected(true,true);
            Assert.False(b.IsListCard);
            Assert.False(check.enabled);
            Assert.Greater(Read(b).r,.95f,"Switching back to a tab restores its gold fill");
            b.SetSelection(null,true);
            Assert.AreEqual(execute,Read(b));
        }

        [Test]
        public void ActionPrioritySurvivesHoverAndPress([Values] bool hover, [Values] bool down)
        {
            var b = UiKit.Button(root.transform,null,"강화",20,ButtonKind.Light,()=>{});
            b.Fx.Hover = hover;
            b.Fx.Down = down;
            Color action = Read(b);
            Assert.GreaterOrEqual(Contrast(action,Pixel(b.Bg,2,3)),3f,"Primary corner");
            Assert.GreaterOrEqual(Contrast(action,UiKit.ActionDetail),4.5f);
            Assert.GreaterOrEqual(Contrast(action,UiKit.ActionGain),4.5f);
            b.SetKind(ButtonKind.Secondary);
            var other = Read(b);
            Assert.GreaterOrEqual(Contrast(action,other),1.5f,"Action and secondary surfaces");
            Assert.AreEqual(other,Pixel(b.Bg,2,3),"Secondary must not carry primary brackets");
            b.SetKind(ButtonKind.Buy);
            var price = Read(b);
            Assert.GreaterOrEqual(Contrast(price,UiKit.ActionGain),4.5f);
            Assert.AreNotEqual(action,price);
            b.SetKind(ButtonKind.Danger);
            var warning = Read(b);
            b.SetKind(ButtonKind.DangerFill);
            Assert.AreNotEqual(warning,Read(b));
        }

        [Test]
        public void UnselectedArtAndInkReturnAfterDisabling()
        {
            var b = UiKit.Button(root.transform,UiKit.Ic("coin"),"강화",20,ButtonKind.Secondary,()=>{});
            b.SetSelected(false,true);
            Color idle = Read(b);
            Color ink = b.Label.color * b.Label.canvasRenderer.GetColor();
            Assert.Greater(Contrast(idle,ink),9f);
            Assert.AreEqual(Color.white,b.Icon.canvasRenderer.GetColor());
            b.SetSelected(true,true);
            b.SetInteractable(false);
            var off = Read(b);
            Color faded = b.Label.color * b.Label.canvasRenderer.GetColor();
            Assert.Less(Contrast(off,faded),5.5f);
            Assert.That(b.Icon.canvasRenderer.GetAlpha(),Is.InRange(.25f,.4f));
            b.Fx.Hover = b.Fx.Down = true;
            b.SetIcon(UiKit.Ic("pickaxe"));
            Assert.AreEqual(off,Read(b));
            Assert.AreEqual(faded,b.Label.color * b.Label.canvasRenderer.GetColor());
            Assert.That(b.Icon.canvasRenderer.GetAlpha(),Is.InRange(.25f,.4f));
            b.Fx.Hover = b.Fx.Down = false;
            b.SetInteractable(true);
            Read(b);
            Assert.AreEqual(Color.white,b.Icon.canvasRenderer.GetColor());
            b.SetSelected(false,true);
            Assert.AreEqual(idle,Read(b));
            Assert.AreEqual(ink,b.Label.color * b.Label.canvasRenderer.GetColor());
            Assert.AreEqual(Color.white,b.Icon.canvasRenderer.GetColor());
        }

        [Test]
        public void ChoiceAndAvailabilityAreIndependentEvenWhenPooled()
        {
            var b = UiKit.Button(root.transform,null,"선택",20,ButtonKind.Light,()=>{});
            Color action = Read(b);
            b.SetSelected(false,true);
            var idle = Read(b);
            Assert.AreEqual(idle.r,idle.g);
            Assert.AreEqual(idle.g,idle.b);
            Assert.Greater(Surface(b,16).r,Surface(b,2).r,"Light raised upper edge");
            b.Fx.Hover = true;
            Assert.Greater(Read(b).r,idle.r);
            b.Fx.Hover = false;
            Assert.AreNotEqual(action,idle);
            b.SetSelected(true,true);
            var chosen = Read(b);
            Assert.Greater(chosen.r,chosen.b+.4f);
            Assert.AreNotEqual(action,chosen);
            Assert.Greater(Contrast(chosen,Surface(b,3)),3f,"Selected underline");
            b.SetInteractable(false);
            b.Fx.Hover = true;
            b.Fx.Down = true;
            var disabled = Read(b);
            Assert.AreEqual(disabled.r,disabled.g);
            Assert.AreEqual(disabled.g,disabled.b);
            Assert.IsTrue(b.Selected);
            Assert.Greater(Contrast(disabled,Surface(b,3)),3f,"Disabled selection marker");
            b.SetSelected(false,true);
            Assert.AreEqual(disabled,Read(b));
            Assert.AreEqual(disabled,Surface(b,3));
            Assert.Less(Surface(b,16).r,Surface(b,2).r,"Inactive face should be recessed");
            Assert.Greater(Contrast(idle,disabled),5f);
            Assert.IsFalse(b.Button.IsInteractable());
            b.Fx.Hover = b.Fx.Down = false;
            b.SetInteractable(true);
            Assert.AreEqual(idle,Read(b));
            b.SetSelection(null,true);
            Assert.AreEqual(action,Read(b));
        }

        [Test]
        public void SelectionAndLockWinOverLegacyTintOverrides()
        {
            var b = UiKit.Button(root.transform,null,"선택",20,ButtonKind.Secondary,()=>{});
            b.SetFg(Theme.Bone,Theme.Amber);
            Color normal = Read(b);
            b.SetSelectedColors(Theme.ControlSelected, Theme.Bone);
            b.SetSelected(true,true);
            Color selected = Read(b);
            Assert.Greater(selected.r,normal.r);
            b.SetLocked(true);
            b.SetInteractable(true);
            Assert.IsFalse(b.Button.interactable);
            Assert.Greater(Contrast(Read(b),normal),3f);
            b.SetLocked(false);
            Assert.AreEqual(selected,Read(b));
        }
    }
}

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
        {
            var source = button.Bg.sprite.texture;
            var target = RenderTexture.GetTemporary(source.width,source.height,0,
                RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            var pixel = new Texture2D(1,1,TextureFormat.RGBA32,false);
            try
            {
                Graphics.CopyTexture(source, target);
                RenderTexture.active = target;
                pixel.ReadPixels(new Rect(source.width/2,fromBottom<0 ? source.height/2 : fromBottom,1,1),0,0,false);
                return pixel.GetPixel(0,0) * button.Bg.color * button.Bg.canvasRenderer.GetColor();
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

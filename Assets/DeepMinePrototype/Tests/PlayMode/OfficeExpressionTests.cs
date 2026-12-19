using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DeepMine.Tests
{
    public sealed class OfficeExpressionTests
    {
        [Test]
        public void AllEighteenPngFramesAreReadableAndMatchedToTheirSprites()
        {
            using var atlas = new MinerPartAtlas(office:true);
            var files = new HashSet<string>();
            var image = new Texture2D(2,2,TextureFormat.RGBA32,false);
            try
            {
                for (int i = 0; i < OfficeEyes.Count; ++i)
                {
                    string name = OfficeEyes.FileName(i);
                    Assert.IsTrue(files.Add(name));
                    string path = Path.Combine(OfficeEyes.FrameDirectory, name);
                    Assert.IsTrue(image.LoadImage(File.ReadAllBytes(path)), path);
                    var sprite = atlas.Expression((MinerExpression)(i/2), i%2 == 1);
                    Assert.AreEqual(name, sprite.name);
                    // Check the whole 16x6 region, even if a custom frame is
                    // asymmetric, deliberately blank or has transparent edges.
                    for (int y = 0; y < 6; y++)
                    for (int x = 0; x < 16; x++)
                    {
                        Color32 src = image.GetPixel((2*x+1)*image.width/32, image.height-1-(2*y+1)*image.height/12);
                        Color32 dst = sprite.texture.GetPixel((int)sprite.rect.x+12+x, (int)sprite.rect.y+9-y);
                        if (src.a == 255) Assert.AreEqual(src, dst, name);
                        Assert.AreEqual(255, dst.a, name);
                    }
                }
            }
            finally { Object.Destroy(image); }
            Assert.AreEqual(18, files.Count);
        }

        [Test]
        public void ChangingOnePngInPlaceUpdatesItsSpriteAndKeepsTheOthersIntact()
        {
            string dir = Path.Combine(Application.temporaryCachePath, "EyeTest-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var image = new Texture2D(16,6,TextureFormat.RGBA32,false);
            try
            {
                for (int i=0; i<OfficeEyes.Count; ++i)
                {
                    var name = OfficeEyes.FileName(i);
                    File.Copy(Path.Combine(OfficeEyes.FrameDirectory,name), Path.Combine(dir,name));
                }
                using var atlas = new MinerPartAtlas(office:true, eyeDirectory:dir);
                var smile = atlas.Expression(MinerExpression.Smile,false);
                string path = Path.Combine(dir, smile.name);
                var old = smile.texture.GetPixels32();
                Assert.IsFalse(atlas.RefreshEyes(0));
                var pixels = new Color32[16*6];
                var mark = new Color32(53,198,137,255);
                pixels[5*16] = mark;
                pixels[15] = new Color32(255,255,255,128);
                image.SetPixels32(pixels);
                image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
                File.SetLastWriteTimeUtc(path,System.DateTime.UtcNow.AddMinutes(1));
                Assert.IsFalse(atlas.RefreshEyes(.1));
                Assert.IsTrue(atlas.RefreshEyes(.6));
                Assert.AreSame(smile,atlas.Expression(MinerExpression.Smile,false));
                var current = smile.texture.GetPixels32();
                int stride = smile.texture.width;
                int start = ((int)smile.rect.y+4)*stride+(int)smile.rect.x+12;
                Assert.AreEqual(mark, current[start+5*stride]);
                Assert.AreEqual(new Color32(68,56,86,255), current[start+5*stride+15]);
                Assert.That(current[start+15].r, Is.InRange(151,155));
                // No changes to other cells or the head outside the eye window.
                for (int y=0; y<6; y++)
                    System.Array.Copy(old,start+y*stride,current,start+y*stride,16);
                CollectionAssert.AreEqual(old,current);
                var good = smile.texture.GetPixels32();
                File.WriteAllBytes(path,new byte[] { 137,80 });
                LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex(@"\[OfficeEyes\].*02_Smile_Rest"));
                Assert.IsFalse(atlas.RefreshEyes(1.2));
                CollectionAssert.AreEqual(good,smile.texture.GetPixels32());
                File.Copy(Path.Combine(OfficeEyes.FrameDirectory,smile.name),path,true);
                Assert.IsTrue(atlas.RefreshEyes(2));
                CollectionAssert.AreEqual(old,smile.texture.GetPixels32());
            }
            finally
            {
                Object.Destroy(image);
                foreach (string file in Directory.GetFiles(dir,"*.png")) File.Delete(file);
                Directory.Delete(dir);
            }
        }

        [UnityTest]
        public IEnumerator ExpressionsRespectPoseMotionAndRearView()
        {
            bool prior = GameBootstrap.TestMode;
            MinerPartAtlas atlas = null;
            RectTransform sheet = null;
            try
            {
                GameBootstrap.TestMode = true;
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int j = 0; j < 24; j++) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                host.World.RequestStageEnd();
                float deadline = UiTime.Now + 12;
                while ((!host.Hud.Front.StageHubOpen || host.Hud.Front.StageFading) && UiTime.Now < deadline)
                    yield return null;
                var canvas = GameObject.Find("StageHub").GetComponentInParent<Canvas>().rootCanvas;
                sheet = UiKit.Flat("Face proofs", canvas.transform, new Color32(23,20,35,255)).rectTransform;
                UiKit.Stretch(sheet,0,0,0,0);
                var cards = UiKit.Rect("Faces", sheet);
                UiKit.Center(cards,0,0,1560,960);
                var size = host.Hud.LogicalSize;
                cards.localScale = Vector3.one * Mathf.Min(size.x/1592, size.y/992);
                atlas = new MinerPartAtlas(office: true);
                using var mine = new MinerPartAtlas();
                string[] titles = { "일반", "눈웃음", "눈물", "언짢음", "화남", "당황", "졸림", "놀람", "뿌듯함" };
                foreach (MinerExpression mood in System.Enum.GetValues(typeof(MinerExpression)))
                {
                    int i = (int)mood, id = i % 7;
                    var card = UiKit.Flat(titles[i], cards, new Color32(44,41,63,255)).rectTransform;
                    UiKit.Center(card,(i%3-1)*520,(1-i/3)*320,496,296);
                    var body = UiKit.Rect("Rig",card);
                    UiKit.Stretch(body,0,0,0,0);
                    var rig = Object.Instantiate(host.Catalog.characterPrefabs[id],body).GetComponent<CharacterVisualRig>();
                    rig.UseDots(atlas,id);
                    rig.ResetPose();
                    rig.SetTool(null,ToolStyle.Pickaxe);
                    rig.transform.localPosition = new Vector3(-94,-121);
                    rig.transform.localScale = Vector3.one*(9.5f*MinerPartAtlas.Ppu);
                    var face = rig.Joint(RigJoint.Head).GetComponent<SpriteRenderer>();
                    Sprite Pose(AnimState state, float time)
                    {
                        rig.Pose(state,1,0f,time,0f,host.World.Defs.Balance.swingImpactFraction,Vector2.right);
                        return face.sprite;
                    }
                    rig.SetOfficeExpression(mood,false);
                    var rest = mood == MinerExpression.Normal ? atlas.Front(id,RigJoint.Head) : atlas.Expression(mood,false);
                    var accent = mood == MinerExpression.Normal ? atlas.Blink(id) : atlas.Expression(mood,true);
                    Assert.AreSame(atlas.Rear(id,RigJoint.Head),Pose(AnimState.Ladder,0));
                    bool varied = false;
                    for (int f = 0; f <= 80; f++)
                        if (Pose(AnimState.Idle,f*.05f)==accent) { varied=true; break; }
                    Assert.IsTrue(varied, titles[i]);
                    rig.SetOfficeExpression(mood,true);
                    for (int f = 0; f <= 80; f++) Assert.AreSame(rest,Pose(AnimState.Idle,4f+f*.05f));
                    var original = mine.Front(id,RigJoint.Head);
                    foreach (var frame in new[] { rest, accent })
                    {
                        Assert.AreSame(rig.toolRenderer.sprite.texture, frame.texture);
                        Assert.AreEqual(atlas.Front(id,RigJoint.Helmet).pixelsPerUnit*2, frame.pixelsPerUnit);
                        Assert.AreEqual(atlas.Front(id,RigJoint.Torso).pixelsPerUnit*2, frame.pixelsPerUnit);
                        Assert.AreEqual(original.rect.size*2, frame.rect.size);
                        Assert.AreEqual(original.pivot*2, frame.pivot);
                        Assert.AreEqual(FilterMode.Point, frame.texture.filterMode);
                        Assert.AreEqual(original.texture.height, frame.texture.height);
                    }
                    rig.toolRenderer.enabled=false;
                    body.gameObject.AddComponent<MenuMinerGraphic>().Bind(rig);
                    var divider = UiKit.Flat("Divider",card,new Color32(95,89,119,255));
                    UiKit.Center(divider.rectTransform,28,0,2,104);
                    var text = UiKit.Line(card,titles[i],Theme.F32,Theme.Bone,TextAnchor.MiddleCenter);
                    UiKit.Center(text.rectTransform,134,0,196,54);
                }
                yield return null;
                yield return null;
                string dir = GameBootstrap.Arg("-dmLobbyFrames");
                if (!string.IsNullOrWhiteSpace(dir)) ViewSize.Capture(Path.Combine(dir,"faces.png"));
            }
            finally
            {
                if (sheet!=null) Object.Destroy(sheet.gameObject);
                atlas?.Dispose();
                GameBootstrap.TestMode = prior;
            }
        }
    }
}

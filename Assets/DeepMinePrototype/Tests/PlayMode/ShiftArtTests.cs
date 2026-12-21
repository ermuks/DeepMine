using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public class ShiftArtTests
    {
        private static void Shot(string name)
        {
            string dir = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrWhiteSpace(dir)) ViewSize.Capture(Path.Combine(dir,name+".png"));
        }

        private static RectTransform Get(string name)
        {
            GameObject o = GameObject.Find(name);
            Assert.IsNotNull(o,name);
            return (RectTransform)o.transform;
        }

        private static void CheckPitch(RawImage part)
        {
            var size = part.rectTransform.rect.size;
            var texels = part.uvRect.size * new Vector2(part.texture.width,part.texture.height);
            Assert.AreEqual(FilterMode.Point,part.texture.filterMode);
            Assert.AreEqual(8f,size.x/texels.x,.001f,part.name);
            Assert.AreEqual(8f,size.y/texels.y,.001f,part.name);
        }

        [UnityTest]
        public IEnumerator SharedGridProgressAndTranslations()
        {
            bool prior = GameBootstrap.TestMode;
            try
            {
                GameBootstrap.TestMode = true;
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i=0;i<24;i++) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                var w = host.World;
                // The initial office appears behind a fade. Wait until its
                // phase and controls agree before asking to leave it.
                float deadline = Time.realtimeSinceStartup + 10f;
                while ((!host.Hud.Front.StageHubOpen || host.Hud.Front.StageFading) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.IsTrue(host.Hud.Front.StageHubOpen);
                Assert.IsFalse(host.Hud.Front.StageFading);
                if (w.StagePhase == StagePhase.Hub) w.StartStage();
                yield return StagePlayWait.AfterDeparture(host);
                if (!host.IsPaused) host.TogglePause();
                host.SetSpeed(10);
                w.Wallet.Earn(12345678000L);
                yield return new WaitForSecondsRealtime(.55f);
                Assert.IsNull(GameObject.Find("StaminaValue"));
                Assert.IsNull(GameObject.Find("AutoMiningValue"));
                Shot("mine-locked");
                var stage = Get("StageStrip");
                // ViewSize.AdoptCanvas renders the HUD through a moving camera offscreen.
                // Compare the same pixels across scenes, including after the camera pans.
                Vector2 Pixel(Vector3 world) => RectTransformUtility.WorldToScreenPoint(
                    ViewSize.Offscreen ? host.CameraCtl.Cam : null, world);
                float left = Pixel(stage.TransformPoint(stage.rect.min)).x;
                var pos = Pixel(stage.position);
                var size = stage.rect.size;
                w.RestoreStage(14,false,800,-97852,0);
                w.ResumeCargoRun(null);
                w.StageEarnedCents = 12345678000L;
                w.Upgrades.SetLevel("crew.recruit",1);
                for (int i=0;i<7;i++) DebugWorldTools.SpawnWorker(w,6+i*.4,0);
                foreach (var lang in new[]{ Language.Korean,Language.English,Language.Japanese })
                {
                    host.SetLanguage(lang);
                    yield return new WaitForSecondsRealtime(1.25f);
                    Assert.IsTrue(host.Hud.Front.StageHubOpen);
                    Shot("office-"+lang);
                    var report = Get("Shift report");
                    Assert.AreEqual(size,report.rect.size);
                    Assert.Less(Vector2.Distance(pos,Pixel(report.position)),.5f);
                    foreach (var part in Get("Office room").GetComponentsInChildren<RawImage>(true))
                        CheckPitch(part);
                    foreach (var label in report.GetComponentsInChildren<Text>())
                        Assert.LessOrEqual(label.preferredWidth,label.rectTransform.rect.width+2f,label.text);
                }
                w.Upgrades.SetLevel("player.dynamite",1);
                w.StartStage();
                yield return StagePlayWait.AfterDeparture(host);
                yield return new WaitForSecondsRealtime(.6f);
                Shot("mine-japanese");
                stage = Get("StageStrip");
                Assert.AreEqual(size.x,stage.rect.width,.5f);
                Assert.IsNull(GameObject.Find("AutoMiningTimer"));
                Assert.IsNotNull(GameObject.Find("AutoMiningValue"));
                Assert.AreEqual(left,Pixel(stage.TransformPoint(stage.rect.min)).x,.5f);
                var rush = Get("DeepRush");
                var pause = Get("Paused");
                Assert.AreEqual(Pixel(rush.position).x,Pixel(pause.position).x,.5f);
                Assert.Less(Pixel(pause.TransformPoint(pause.rect.max)).y,Pixel(rush.TransformPoint(rush.rect.min)).y);
                host.SetLanguage(Language.English);
                yield return new WaitForSecondsRealtime(.5f);
                Shot("mine-english");
            }
            finally { GameBootstrap.TestMode = prior; }
        }
    }
}

using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public sealed class TitleMenuTests
    {
        private static TitleAction Find(string name) =>
            Array.Find(GameObject.Find("MainMenu").GetComponentsInChildren<TitleAction>(), a => a.name == name);

        private static IEnumerator View(string name)
        {
            yield return new WaitForSecondsRealtime(.24f);
            yield return null;
            var root = GameObject.Find("MainMenu").GetComponent<RectTransform>();
            var corners = new Vector3[4];
            var actions = root.GetComponentsInChildren<TitleAction>();
            for (int i=0;i<actions.Length;++i)
            {
                var rt = (RectTransform)actions[i].transform;
                rt.GetWorldCorners(corners);
                foreach (var corner in corners)
                    Assert.IsTrue(root.rect.Contains(root.InverseTransformPoint(corner)),rt.name);
                foreach (var t in rt.GetComponentsInChildren<Text>())
                    Assert.LessOrEqual(t.preferredWidth,t.rectTransform.rect.width+2,t.text);
                var rect = new Rect(corners[0],corners[2]-corners[0]);
                for (int j=0;j<i;++j)
                {
                    ((RectTransform)actions[j].transform).GetWorldCorners(corners);
                    Assert.IsFalse(rect.Overlaps(new Rect(corners[0],corners[2]-corners[0])),
                        rt.name+" overlaps "+actions[j].name);
                }
            }
            string folder = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder,"title-"+name+".png"));
        }

        [UnityTest]
        public IEnumerator SettingsExplainFixedCameraAndKeepThePreviousChoice()
        {
            bool prior = GameBootstrap.TestMode;
            bool motion = DeviceSettings.ReduceMotion;
            int follow = DeviceSettings.CameraFollow;
            try
            {
                GameBootstrap.TestMode = true;
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; ++i) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                host.SetLanguage(Language.Korean);
                yield return null;
                DeviceSettings.ReduceMotion = false;
                DeviceSettings.CameraFollow = 2;
                var front = host.Hud.Front;
                front.OpenSystem(SystemPage.Settings, true);
                yield return null;
                Assert.IsFalse(host.Hud.WorldLayer.GetComponent<Canvas>().enabled);
                var motionSwitch = front.SystemProbe("sys_motion");
                bool Visible(string word) => Array.Exists(motionSwitch.parent.parent.GetComponentsInChildren<Text>(), t => t.text == word);
                void CheckSwitch(bool on)
                {
                    Assert.AreEqual(on, DeviceSettings.ReduceMotion);
                    Assert.AreEqual(on, motionSwitch.Find("Switch/On").gameObject.activeInHierarchy);
                    Assert.AreEqual(!on, motionSwitch.Find("Switch/Off").gameObject.activeInHierarchy);
                    Assert.AreEqual(on ? "켜짐" : "꺼짐", motionSwitch.GetComponent<UiTip>().Title);
                    Assert.IsNull(motionSwitch.GetComponentInChildren<Text>());
                }
                Assert.IsTrue(Visible("v" + Application.version));
                CheckSwitch(false);
                Assert.IsTrue(Visible("강"));
                motionSwitch.GetComponent<Button>().onClick.Invoke();
                yield return new WaitForSecondsRealtime(.22f);
                CheckSwitch(true);
                Assert.IsTrue(Visible("모션 줄이기 사용 중"));
                Assert.IsFalse(Visible("강"));
                string folder = GameBootstrap.Arg("-dmLobbyFrames");
                if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder,"settings-motion.png"));
                motionSwitch.GetComponent<Button>().onClick.Invoke();
                yield return null;
                CheckSwitch(false);
                Assert.IsFalse(Visible("모션 줄이기 사용 중"));
                Assert.IsTrue(Visible("강"));
                Assert.AreEqual(2, DeviceSettings.CameraFollow);
                front.CloseSystem(true);
                Assert.IsTrue(host.Hud.WorldLayer.GetComponent<Canvas>().enabled);
            }
            finally
            {
                DeviceSettings.ReduceMotion = motion;
                DeviceSettings.CameraFollow = follow;
                GameBootstrap.TestMode = prior;
            }
        }

        [UnityTest]
        public IEnumerator WindowClosePersistsUnpaidStockOnceAndProtectsTitleAndLockedSlots()
        {
            var prior = GameBootstrap.TestMode;
            var temp = Path.Combine(Application.temporaryCachePath, "WindowClose-" + Guid.NewGuid().ToString("N"));
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var slot = typeof(GameBootstrap).GetField("saveDir", flags);
            var interactive = typeof(GameBootstrap).GetField("interactive", flags);
            var locked = typeof(GameBootstrap).GetField("saveLockReason", flags);
            var exit = typeof(GameBootstrap).GetMethod("SaveBeforeExit", flags);
            GameBootstrap host = null;
            string old = null;
            try
            {
                GameBootstrap.TestMode = true;
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                yield return null;
                host = GameBootstrap.Instance;
                old = (string)slot.GetValue(host);
                Directory.CreateDirectory(temp);
                slot.SetValue(host, temp);
                void CloseWindow() => exit.Invoke(host, new object[] { true });
                host.AutosaveEnabled = true;
                host.CloseMainMenu();
                CloseWindow();
                Assert.IsFalse(host.HasSave, "Batch play must not write on exit");
                interactive.SetValue(host, true);
                typeof(GameBootstrap).GetField("menuOpen", flags).SetValue(host, true);
                CloseWindow();
                Assert.IsFalse(host.HasSave, "First launch title created a save");
                host.CloseMainMenu();
                locked.SetValue(host, "read failed");
                CloseWindow();
                Assert.IsFalse(host.HasSave, "Protected slot was replaced");
                locked.SetValue(host, null);
                host.SaveGame(true);
                string file = SaveSystem.SlotPath(temp, SaveSystem.MainSlot);
                var previous = File.ReadAllBytes(file);
                var stock = host.World.Market.Capture();
                stock.cells[1] += 321;
                host.World.Market.Restore(stock);
                CloseWindow();
                var saved = SaveSystem.Read(temp, SaveSystem.MainSlot);
                CollectionAssert.AreEqual(stock.cells, saved.market.cells);
                Assert.AreEqual(stock.trades, saved.market.trades);
                CloseWindow();
                CollectionAssert.AreEqual(previous, File.ReadAllBytes(file + ".bak"));
            }
            finally
            {
                if (host != null && old != null)
                {
                    host.AutosaveEnabled = false;
                    interactive.SetValue(host, false);
                    locked.SetValue(host, null);
                    slot.SetValue(host, old);
                }
                if (Directory.Exists(temp)) Directory.Delete(temp, true);
                GameBootstrap.TestMode = prior;
            }
        }

        [UnityTest]
        public IEnumerator FreshLanguageResumeAndModalFocus()
        {
            bool prior = GameBootstrap.TestMode;
            string temp = Path.Combine(Application.temporaryCachePath,"Title-"+Guid.NewGuid().ToString("N"));
            string old = null;
            var flags = BindingFlags.Instance|BindingFlags.NonPublic;
            var slot = typeof(GameBootstrap).GetField("saveDir",flags);
            GameBootstrap host = null;
            try
            {
                GameBootstrap.TestMode = true;
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i=0;i<24;++i) yield return null;
                host = GameBootstrap.Instance;
                old = (string)slot.GetValue(host);
                Directory.CreateDirectory(temp);
                slot.SetValue(host,temp);
                DeviceSettings.Load(temp);
                typeof(GameBootstrap).GetField("menuOpen",flags).SetValue(host,true);
                host.Hud.SyncFront();
                host.SetLanguage(Language.Korean);
                yield return View("first");
                Assert.IsNull(Find("Continue"));
                Assert.IsNotNull(Find("NewGame"));
                // The game camera can move while the title stays in the same screen position.
                Vector2 SignPosition(RectTransform button, float faceOffset) =>
                    RectTransformUtility.WorldToScreenPoint(ViewSize.Offscreen ? host.CameraCtl.Cam : null,
                        button.TransformPoint(new Vector3(0, faceOffset, 0)));
                var fresh = (RectTransform)Find("NewGame").transform;
                var first = SignPosition(fresh, 0);
                var anchor = fresh.anchoredPosition;
                var click = new PointerEventData(EventSystem.current);
                Find("NewGame").OnPointerEnter(click);
                yield return View("hover");
                Find("NewGame").OnPointerExit(click);
                Find("English").onClick.Invoke();
                yield return View("english");
                Assert.IsTrue(DeviceSettings.Load(temp));
                Assert.AreEqual(Language.English,DeviceSettings.TitleLanguage);
                host.AutosaveEnabled = true;
                typeof(GameBootstrap).GetField("autosaveTimer",flags).SetValue(host,0f);
                yield return null;
                host.AutosaveEnabled = false;
                Assert.IsFalse(host.HasSave);
                Find("日本語").onClick.Invoke();
                yield return View("japanese");
                Assert.IsNull(Find("Continue"));
                Find("한국어").onClick.Invoke();
                yield return View("korean");
                Find("NewGame").onClick.Invoke();
                Assert.IsFalse(host.MenuOpen);
                var world = host.World;
                Assert.IsTrue(world.ContinuousMining);
                Assert.AreEqual(1, world.Crew.Count, "New games include the starter miner");
                for (int i=0;i<6;i++) DebugWorldTools.SpawnWorker(world,6+i*.5,0);
                Assert.AreEqual(7,world.Crew.Count);
                host.DevAddMoney(12345678);
                world.MaxMinedDepthCells = 2165;
                host.OpenMainMenu();
                yield return View("resume");
                var go = Find("Continue");
                Assert.IsNotNull(go);
                Assert.AreSame(go, GameObject.Find("Mine record").GetComponentInParent<TitleAction>());
                var resume = (RectTransform)go.transform;
                Assert.AreEqual(anchor, resume.anchoredPosition + Vector2.up * 38);
                Assert.AreEqual(first, SignPosition(resume, 38));
                var front = host.Hud.Front;
                front.NavigateTitle(0,0,1,false);
                yield return View("focus");
                front.NavigateTitle(0,1,0,false);
                front.NavigateTitle(0,0,0,true);
                Assert.IsTrue(front.ConfirmOpen);
                front.NavigateTitle(0,0,0,true);
                Assert.IsTrue(front.ConfirmOpen);
                yield return View("restart");
                var focus = GameObject.Find("Keyboard focus").GetComponent<RectTransform>();
                var cancel = (RectTransform)focus.parent;
                Assert.Greater(focus.rect.width,cancel.rect.width);
                Assert.Greater(focus.rect.height,cancel.rect.height);
                front.NavigateTitle(0,0,0,true);
                Assert.IsFalse(front.ConfirmOpen);
                Assert.AreSame(world,host.World);
                Assert.IsTrue(host.MenuOpen);
                Assert.AreSame(Find("NewGame").transform,focus.parent);
                yield return null;
                front.NavigateTitle(0,-1,0,false);
                front.NavigateTitle(0,-1,0,false);
                Assert.AreSame(Find("한국어").transform,focus.parent);
                front.NavigateTitle(1,0,0,false);
                front.NavigateTitle(1,0,0,false);
                Assert.AreSame(Find("Audio").transform,focus.parent);
                front.NavigateTitle(0,0,0,true);
                yield return View("audio");
                Assert.IsTrue(front.MenuAudioOpen);
                front.NavigateTitle(0,1,0,false);
                var fader = focus.parent.GetComponent<Slider>();
                Assert.IsNotNull(fader);
                float level = fader.value;
                front.NavigateTitle(-1,0,0,false);
                Assert.AreEqual(level-5,fader.value);
                front.NavigateTitle(1,0,0,false);
                front.NavigateTitle(0,-1,0,false);
                front.NavigateTitle(0,0,0,true);
                Assert.IsFalse(front.MenuAudioOpen);
                Assert.IsTrue(host.MenuOpen);
                Assert.AreSame(Find("Audio").transform,focus.parent);
                yield return null;
                for (int i=0;i<3;i++) front.NavigateTitle(-1,0,0,false);
                front.NavigateTitle(0,0,0,true);
                yield return View("resume-en");
                Assert.AreSame(Find("English").transform,GameObject.Find("Keyboard focus").transform.parent);
                Find("日本語").OnPointerDown(click);
                Find("日本語").OnPointerUp(click);
                Find("日本語").onClick.Invoke();
                yield return View("resume-ja");
                host.Hud.Front.NavigateTitle(0,0,0,true);
                Assert.IsFalse(host.MenuOpen);
                Assert.AreSame(world,host.World);
            }
            finally
            {
                if (host != null && old != null)
                {
                    host.AutosaveEnabled = false;
                    slot.SetValue(host,old);
                    DeviceSettings.Load(old);
                }
                if (Directory.Exists(temp)) Directory.Delete(temp,true);
                GameBootstrap.TestMode = prior;
            }
        }
    }
}

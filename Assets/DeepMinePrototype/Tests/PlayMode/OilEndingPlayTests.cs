using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public class OilEndingPlayTests
    {
        // The canvas clamps unusually slow frames, so capture against its own clock.
        private static IEnumerator Frame(string name, float seconds)
        {
            float until = UiTime.Now + seconds;
            float timeout = Time.realtimeSinceStartup + 20f;
            while (UiTime.Now < until && Time.realtimeSinceStartup < timeout) yield return null;
            yield return null;
            Assert.GreaterOrEqual(UiTime.Now, until, "UI clock stalled");
            string folder = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder, name + ".png"));
        }

        private static void Click(RectTransform rect)
        {
            Assert.IsNotNull(rect);
            var button = rect.GetComponent<Button>();
            Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(), rect.name);
            button.onClick.Invoke();
        }

        // This small shaft fits the atlas at its native 16 cm sampling in both axes.
        private static void AssertSquarePixels(RawImage image)
        {
            Rect rect = image.rectTransform.rect, uv = image.uvRect;
            Assert.Greater(uv.width, 0f);
            Assert.Greater(uv.height, 0f);
            Assert.GreaterOrEqual(uv.xMin, -.00001f);
            Assert.LessOrEqual(uv.xMax, 1.00001f);
            float sx = rect.width / (uv.width * image.texture.width);
            float sy = rect.height / (uv.height * image.texture.height);
            Assert.AreEqual(1f, sx/sy, .0001f, image.name);
        }

        // A short test shaft ending one cell above oil, then use the normal hit
        // pipeline for the discovery. No stage-clear or victory flags are set by the test.
        private static void ReachOil(GameWorld w)
        {
            w.RestoreStage(14, false, 800, -90000, 0);
            w.StageUnlocked = 14;
            // The chamber has no route to the post. A voluntary return must
            // settle the player's load once without recalling the crew.
            w.StartStage();
            Assert.AreEqual(1000, w.StageGoalDepth);
            Assert.IsFalse(w.StageCleared);
            DebugWorldTools.Carve(w, 3, -999.9, 13, -996);
            w.Nav.NodeOfFoot(8, -999.9, out int nx, out int ny);
            w.Player.Motor.Teleport(w.Nav, nx, ny);
            long y = w.StageFloorCellY;
            w.Terrain.BeginBatch();
            try { w.Terrain.SetCell(800, y, w.Defs.Materials.IdOf("Soil")); }
            finally { w.Terrain.EndBatch(); }
            var shape = MiningShape.Make(MiningShapeType.Square, 1, 1, 800, y, 0, -1);
            var hit = w.Mining.Strike(shape, w.Player.Gate, w.Player.Backpack,
                new StrikeResult(w.Defs.Materials.Count));
            Assert.AreEqual(1, hit.Removed);
            w.OnStrikeCompleted(w.Player, shape, hit);
            Assert.IsTrue(w.OilFieldReached && w.StageCleared);
        }

        private static IEnumerator CheckGoal(GameBootstrap host, string shot, string hintKey)
        {
            var panels = host.Hud.Panels;
            var w = host.World;
            Assert.AreEqual("1 km", HudController.GoalText(w).Replace('\u00A0', ' ').Replace('\u202F', ' '));
            panels.ShowGoal();
            yield return Frame(shot, .45f);
            Assert.AreEqual(PanelId.Goal, panels.Open);
            string expected = w.Defs.Loc.T(hintKey);
            var visible = Object.FindObjectsByType<Text>();
            Assert.IsTrue(System.Array.Exists(visible, label => label.text == expected), expected);
            Assert.IsFalse(System.Array.Exists(visible, label => label.text == w.Defs.Loc.T("goal.hint")));
            panels.Close();
            yield return null;
        }

        [UnityTest]
        public IEnumerator DiscoverInstallReplayAndContinue() => CheckEnding(1);

        [UnityTest]
        public IEnumerator SteadyDrawAndDerrickLights() => CheckEnding(0);

        [UnityTest]
        public IEnumerator InstallIsClickableAndTheOriginalReceiptSurvivesLanguageChanges()
        {
            bool previous = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; i++) yield return null;
                var host = GameBootstrap.Instance;
                host.CloseMainMenu();
                var w = host.World;
                w.RestoreStage(w.FinalStageNumber, true, 800, -100000, 0);
                w.Exploration.OilSamples = 5;
                w.RestoreColony(new ColonySave { passageCount = 50, passageOpenings = 100 });
                Assert.AreEqual(1350, w.FirstOilLitres(0));
                foreach (var language in new[] { Language.English, Language.Japanese, Language.Korean })
                {
                    host.SetLanguage(language);
                    var front = host.Hud.Front;
                    yield return Frame("receipt-" + language + "-office", 1.3f);
                    var install = front.OilInstallRect;
                    Assert.IsNotNull(install);
                    var point = RectTransformUtility.WorldToScreenPoint(host.CameraCtl.Cam,
                        install.TransformPoint(install.rect.center));
                    var pointer = new PointerEventData(EventSystem.current) { position = point };
                    var hits = new System.Collections.Generic.List<RaycastResult>();
                    EventSystem.current.RaycastAll(pointer, hits);
                    Assert.IsNotEmpty(hits);
                    Assert.AreSame(install.GetComponent<Button>(), hits[0].gameObject.GetComponentInParent<Button>(),
                        "The survey must not cover the install button");
                    ExecuteEvents.Execute(install.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                    Assert.IsTrue(front.OilEndingOpen && w.OilPipeInstalled);
                    if (!front.OilEndingFinished) Click(front.OilReplayRect);
                    yield return Frame("receipt-" + language, .25f);
                    Assert.AreEqual("1,350 L", GameObject.Find("Oil counter").GetComponent<Text>().text);
                    foreach (string label in new[] { "Oil counter", "Oil phase", "Oil inscription", "Oil gear challenges" })
                    {
                        var t = GameObject.Find(label).GetComponent<Text>();
                        Assert.LessOrEqual(t.preferredWidth, t.rectTransform.rect.width + 1, t.text);
                    }
                    Click(front.OilContinueRect);
                    // Simulate later route changes without overwriting the original receipt.
                    w.RestoreColony(new ColonySave());
                    Assert.AreEqual(1000, w.FirstOilLitres(0));
                    Assert.AreEqual(1350, w.CaptureMineLamp().litres);
                }
            }
            finally { GameBootstrap.TestMode = previous; }
        }

        private static IEnumerator CheckEnding(int well)
        {
            string prefix = well == 1 ? "oil-" : "oil-steady-";
            bool previous = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            bool? motion = null;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; i++) yield return null;
                var host = GameBootstrap.Instance;
                host.SetLanguage(Language.Korean);
                var w = host.World;
                var front = host.Hud.Front;
                string folder = GameBootstrap.ActiveSaveDir;
                Assert.AreEqual(Path.Combine(Path.GetTempPath(), "deepmine_playmode_tests"), folder);
                Assert.AreNotEqual(SaveSystem.DefaultDirectory, folder);
                motion = DeviceSettings.ReduceMotion;
                DeviceSettings.ReduceMotion = false;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                Assert.IsTrue(w.ContinuousMining);
                float deadline = Time.realtimeSinceStartup + 15;
                while ((!front.StageHubOpen || front.StageFading) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.IsTrue(front.StageHubOpen && !front.StageFading && w.StagePhase == StagePhase.Hub);
                Assert.IsNull(front.OilInstallRect);
                StringAssert.Contains("1,000 m", GameObject.Find("Oil objective").GetComponent<Text>().text);
                // The goal sheet belongs to the field HUD. The office closes it
                // each frame, so enter through the actual departure button.
                Click(front.StageHubRect(1));
                yield return StagePlayWait.AfterDeparture(host);
                Assert.IsFalse(front.StageHubOpen || w.DispatchOnly || w.Player.StageHidden);
                yield return CheckGoal(host, prefix + "target", "goal.pipe_hint");
                ReachOil(w);
                Assert.IsFalse(w.CanInstallOilPipe);
                Assert.IsNull(front.OilInstallRect);
                yield return CheckGoal(host, prefix + "found", "goal.pipe_install");
                Assert.AreEqual(1, w.LoadedBags);
                Assert.IsFalse(w.Player.Backpack.IsEmpty);
                Assert.Zero(w.CartLoads);
                var quote = w.UnsoldCents;
                Assert.IsTrue(quote.Sign > 0);
                Assert.AreEqual(w.Sales.Quote(w.Player.Backpack, w.SellMultiplierPermille), quote);
                var priorCash = w.Wallet.BalanceCents;
                var spent = w.Wallet.LifetimeSpentCents;
                var goods = (long[])w.Player.Backpack.Counts.Clone();
                for (int i = 1; i < goods.Length; ++i) goods[i] += w.Market.Count((byte)i);
                long grams = w.Market.Grams() + w.Player.Backpack.MassGrams;
                var oldBonus = w.Market.Premium();
                var trades = w.Market.Trades;
                var expectedIncome = w.Wallet.LifetimeEarnedCents;
                long sales = w.Sales.SalesCount;
                w.RequestStageEnd();
                yield return Frame(prefix + "hub", 1.25f);
                Assert.IsTrue(front.StageHubOpen && !front.StageFading && w.CanInstallOilPipe);
                Assert.AreEqual(StageEnd.Returned, w.LastStageEnd);
                Assert.Zero(w.CartLoads, "Return delivers exactly the carried cargo to storage without cashing out");
                Assert.AreEqual(sales, w.Sales.SalesCount);
                Assert.AreEqual(trades, w.Market.Trades);
                for (int i = 1; i < goods.Length; ++i)
                    Assert.AreEqual(goods[i], w.Market.Count((byte)i), "Cargo mismatch for " + i);
                Assert.AreEqual(grams, w.Market.Grams());
                Assert.AreEqual(oldBonus, w.Market.Premium());
                Assert.Greater(w.MarketQuote().Sign,0);
                var expectedBalance = priorCash - (w.Wallet.LifetimeSpentCents - spent);
                Assert.Zero(w.LoadedBags);
                Assert.AreEqual(expectedBalance, w.Wallet.BalanceCents);
                Assert.AreEqual(expectedIncome, w.Wallet.LifetimeEarnedCents);
                Assert.IsNull(front.StageUnlockRect);
                Assert.AreEqual(0, w.Exploration.OilSamples);
                StringAssert.Contains("유전 발견", GameObject.Find("Oil discovery").GetComponent<Text>().text);
                Assert.Greater(w.FirstOilLitres(0), w.FirstOilLitres(1));
                if (well == 1)
                {
                    // Re-evaluate a visible choice using the same high totals as a mature mine.
                    w.Exploration.OilSamples=5;
                    w.Exploration.Chains=135;
                    w.RestoreColony(new ColonySave {passageCount=35, passageOpenings=90});
                    yield return Frame(prefix+"survey",.3f);
                    foreach (var name in new[] {"Haul yield","Chain yield"})
                    {
                        var row=GameObject.Find(name).GetComponent<Text>();
                        Assert.LessOrEqual(row.preferredWidth,row.rectTransform.rect.width+1,row.text);
                        StringAssert.Contains(name=="Haul yield"?"+245 L":"+135 L",row.text);
                    }
                    for(int i=0;i<2;i++)
                    {
                        var label=front.OilWellRect(i).GetComponentInChildren<Text>();
                        StringAssert.Contains(i==0 ? "1,245 L" : "1,255 L",label.text);
                        Assert.LessOrEqual(label.preferredWidth,label.rectTransform.rect.width+1,label.text);
                    }
                }
                Click(front.OilWellRect(1));
                Assert.AreEqual(1, w.Exploration.Well);
                Sprite WellIcon(int i) => front.OilWellRect(i).Find("Icon").GetComponent<Image>().sprite;
                Assert.AreSame(UiKit.Ic("check", Theme.IconInline), WellIcon(1));
                Assert.AreNotSame(WellIcon(1), WellIcon(0));
                Click(front.OilWellRect(0));
                Assert.AreEqual(0, w.Exploration.Well);
                Assert.AreSame(UiKit.Ic("check", Theme.IconInline), WellIcon(0));
                Assert.AreNotSame(WellIcon(0), WellIcon(1));
                Click(front.OilWellRect(well));
                Assert.AreEqual(well, w.Exploration.Well);
                yield return Frame(prefix + "selected", .25f);
                // In the live office, wages still accrue while a replay runs.
                // Freeze only simulation time to isolate the install/replay transactions.
                if (!host.IsPaused) host.TogglePause();
                var atInstall = w.Clock.SimTime;
                long finalGrams = w.Market.Grams();
                var finalQuote = w.MarketQuote();
                var player = w.Player;
                var balance = w.Wallet.BalanceCents;
                var income = w.Wallet.LifetimeEarnedCents;

                // Opt into real audio with -dmSoundReview. The listener consumes
                // the mix locally while the normal button path drives each part.
                bool audio = GameBootstrap.HasArg("-dmSoundReview") && !GameBootstrap.HasArg("-dmNoSound");
                if (audio)
                {
                    Assert.NotNull(host.GetComponentInChildren<MineAudio>());
                    host.CameraCtl.Cam.gameObject.AddComponent<SoundReview>();
                }
                void CheckParts(bool playing, bool pumping)
                {
                    if (!audio) return;
                    var sources = host.GetComponentsInChildren<AudioSource>();
                    AudioSource Part(string name) => System.Array.Find(sources, a => a.clip != null && a.clip.name == name);
                    Assert.AreEqual(playing, Part("FirstOilFoley").isPlaying);
                    if (!GameBootstrap.HasArg("-dmEffectsOnly"))
                        Assert.AreEqual(playing, Part("FirstOilScore").isPlaying);
                    Assert.AreEqual(pumping, Part(well == 1 ? "FirstOilPressure" : "FirstOilSteady").isPlaying);
                }

                Click(front.OilInstallRect);
                Assert.IsTrue(front.OilEndingOpen && w.OilPipeInstalled);
                Assert.IsFalse(front.OilEndingFinished);
                Assert.IsNull(front.OilInstallRect);
                Assert.IsFalse(w.CanInstallOilPipe);
                float began = UiTime.Now;
                IEnumerator At(string phase, float t) => Frame(prefix + phase, began + t - UiTime.Now);
                yield return At("mouth", 1.4f);
                CheckParts(true, false);
                Assert.IsFalse(front.OilEndingFinished);
                Assert.IsNull(GameObject.Find("First oil medal"));
                Assert.IsNull(GameObject.Find("Oil gear challenges"));
                StringAssert.EndsWith(" m", GameObject.Find("Oil counter").GetComponent<Text>().text);
                var ground = GameObject.Find("Upper galleries").GetComponent<RawImage>();
                Assert.IsNotNull(ground.texture);
                AssertSquarePixels(ground);
                float surface = ground.uvRect.y;
                yield return At("midway", 5.2f);
                Assert.Less(ground.uvRect.y, surface - .3f);
                AssertSquarePixels(ground);
                Assert.IsNull(GameObject.Find("Oil drill"));
                yield return At("lowering", 11.32f);
                Assert.IsNull(GameObject.Find("Upper galleries"));
                ground = GameObject.Find("Lower galleries").GetComponent<RawImage>();
                AssertSquarePixels(ground);
                Assert.Less(ground.uvRect.y, .06f);
                float floor = 2f - 1000f / (ground.texture.height*.16f);
                Assert.Less(ground.uvRect.yMin, floor);
                Assert.Greater(ground.uvRect.yMax, floor);
                Assert.IsNotNull(GameObject.Find("Oil drill").GetComponent<Image>().sprite);
                yield return At("strike", 11.68f);
                CheckParts(true, true);
                AssertSquarePixels(ground);
                Assert.AreEqual("1,000 m", GameObject.Find("Oil counter").GetComponent<Text>().text);
                Assert.IsNotNull(GameObject.Find("Oil strike").GetComponent<Image>().sprite);
                yield return At("extraction", 13.45f);
                StringAssert.EndsWith(" L", GameObject.Find("Oil counter").GetComponent<Text>().text);
                Assert.IsNull(GameObject.Find("First oil medal"));
                Assert.AreEqual(1f, GameObject.Find("Lit mine 4").GetComponent<RawImage>().uvRect.height);
                Assert.AreEqual(0f, GameObject.Find("Lit mine 0").GetComponent<RawImage>().uvRect.height);
                yield return At("complete", 15.55f);
                Assert.IsTrue(front.OilEndingFinished);
                string volume = well == 1 ? "1,255 L" : "720 L";
                void Receipt(string inscription)
                {
                    var counter = GameObject.Find("Oil counter").GetComponent<Text>();
                    Assert.AreEqual(volume, counter.text);
                    Assert.LessOrEqual(counter.preferredWidth, counter.rectTransform.rect.width + 1);
                    Assert.AreEqual(inscription, GameObject.Find("Oil inscription").GetComponent<Text>().text);
                    Assert.IsNotNull(GameObject.Find("First oil medal").GetComponent<Image>().sprite);
                    Assert.IsTrue(GameObject.Find("OilLamp").GetComponent<Button>().IsInteractable());
                    Assert.IsNull(GameObject.Find("Mine descent"));
                    float offset=0;
                    for (int j=0; j<5; j++)
                    {
                        var section = GameObject.Find("Lit mine " + j).GetComponent<RawImage>();
                        AssertSquarePixels(section);
                        Assert.AreEqual(offset,section.uvRect.xMin,.00001f);
                        Assert.AreEqual(0f,section.uvRect.yMin);
                        Assert.AreEqual(1f,section.uvRect.yMax);
                        Assert.AreEqual(section.texture.height,section.rectTransform.rect.height,.001f);
                        offset=section.uvRect.xMax;
                        Assert.AreEqual("The first kilometre",section.texture.name);
                    }
                    Assert.AreEqual(1f,offset,.00001f);
                }
                Receipt("첫 송유 기념패 획득");

                void StudyMine()
                {
                    Canvas.ForceUpdateCanvases();
                    var panel = GameObject.Find("Lit mine 4").GetComponent<RawImage>();
                    var pos = panel.rectTransform.TransformPoint(panel.rectTransform.rect.center);
                    var click = new PointerEventData(EventSystem.current)
                    {
                        position=RectTransformUtility.WorldToScreenPoint(ViewSize.Offscreen?host.CameraCtl.Cam:null,pos),
                        button=PointerEventData.InputButton.Left
                    };
                    var hits = new System.Collections.Generic.List<RaycastResult>();
                    EventSystem.current.RaycastAll(click,hits);
                    Assert.IsNotEmpty(hits);
                    click.pointerPressRaycast=hits[0];
                    Assert.IsNotNull(ExecuteEvents.ExecuteHierarchy(hits[0].gameObject,click,ExecuteEvents.pointerClickHandler));
                    Assert.AreEqual("900 m",GameObject.Find("Oil counter").GetComponent<Text>().text);
                    AssertSquarePixels(GameObject.Find("Lower galleries").GetComponent<RawImage>());
                    Assert.IsNull(GameObject.Find("Oil drill"));
                    click.scrollDelta=Vector2.up;
                    ExecuteEvents.Execute(GameObject.Find("Inspect galleries"),click,ExecuteEvents.scrollHandler);
                    Assert.AreEqual("890 m",GameObject.Find("Oil counter").GetComponent<Text>().text);
                    Assert.IsTrue(front.OilEndingFinished);
                }
                StudyMine();
                Click(front.OilReplayRect);
                Receipt("첫 송유 기념패 획득");

                // Read the file the installation wrote, before any other save action.
                SaveData saved = SaveSystem.Read(folder, "slot0");
                Assert.IsNotNull(saved);
                var loaded = new GameWorld(w.Defs, w.Seed);
                loaded.NewGame();
                SaveSystem.Apply(loaded, saved);
                Assert.IsTrue(loaded.FinalStage && loaded.OilPipeInstalled && loaded.GoalReached);
                Assert.AreEqual(well, loaded.Exploration.Well);
                Assert.AreEqual(finalGrams, loaded.Market.Grams());
                Assert.AreEqual(finalQuote, loaded.MarketQuote());
                Assert.AreEqual(trades, loaded.Market.Trades);
                Assert.AreEqual(balance, loaded.Wallet.BalanceCents);
                Assert.AreEqual(income, loaded.Wallet.LifetimeEarnedCents);
                Assert.AreEqual(well==1, loaded.PressureLamp);
                Assert.AreEqual(w.FirstOilLitres(well), loaded.CaptureMineLamp().litres);
                Assert.AreEqual(w.FirstOilLitres(well), loaded.FirstOilLitres(well));
                Assert.IsFalse(loaded.SelectWell(1 - well));
                Assert.IsFalse(loaded.InstallOilPipe());
                Assert.IsFalse(loaded.UnlockNextStage());

                Click(front.OilReplayRect);
                Assert.IsFalse(front.OilEndingFinished);
                yield return null;
                Click(front.OilReplayRect); // Skip an active replay.
                Assert.IsTrue(front.OilEndingFinished);
                CheckParts(false, false);
                Receipt("첫 송유 기록");
                Click(front.OilContinueRect);
                yield return Frame(prefix + "return", .25f);
                Assert.IsFalse(front.OilEndingOpen);
                Assert.IsNotNull(front.OilInstallRect);
                StringAssert.Contains(volume, front.OilInstallRect.GetComponentInChildren<Text>().text);
                DeviceSettings.ReduceMotion = true;
                Click(front.OilInstallRect);
                Assert.IsTrue(front.OilEndingFinished);
                Receipt("첫 송유 기록");
                Assert.IsNull(GameObject.Find("Oil strike"));
                Assert.IsFalse(front.OilReplayRect.GetComponent<Button>().IsInteractable());
                // Reduced motion settles synchronously. Raycast on the next input frame,
                // after Unity has registered the freshly enabled nested canvas.
                yield return Frame(prefix + "reduced", 0f);
                CheckParts(false, false);
                StudyMine();
                Assert.IsTrue(front.StageBack());
                Receipt("첫 송유 기록");
                Assert.IsTrue(front.StageBack());
                Assert.IsFalse(front.OilEndingOpen);
                Assert.AreEqual(atInstall, w.Clock.SimTime);
                Assert.AreEqual(balance, w.Wallet.BalanceCents);
                Assert.AreEqual(income, w.Wallet.LifetimeEarnedCents);
                Assert.AreSame(player, w.Player);
                host.TogglePause();
                Click(front.StageHubRect(1));
                yield return StagePlayWait.AfterDeparture(host);
                yield return Frame(prefix + "explore", 0f);
                Assert.AreEqual(StagePhase.Running, w.StagePhase);
                Assert.AreEqual(14, w.StageNumber);
                Assert.IsTrue(w.OilPipeInstalled);
                Assert.AreSame(player, w.Player);
                yield return CheckGoal(host, prefix + "installed", "stage.oil_thanks");
            }
            finally
            {
                if (motion.HasValue) DeviceSettings.ReduceMotion = motion.Value;
                GameBootstrap.TestMode = previous;
            }
        }
    }
}

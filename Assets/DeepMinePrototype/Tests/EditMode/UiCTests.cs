using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    /// <summary>
    /// UI-C bundle (storyboard S6, S6b, S7, S4b): the tutorial as a step machine, the Esc order and the system panel's
    /// pages, who gets input behind the panel, where key labels come from, and what "reduce motion" switches off.
    /// Logic only: no window is built. What the screen shows is checked by the -dmUiCRun capture run.
    /// </summary>
    public class UiCTutorialTests
    {
        private static TutorialFacts Facts(bool dug, bool sold, bool upgraded, bool unlocked, bool hired)
        {
            TutorialFacts f = new TutorialFacts();
            f.Dug = dug;
            f.Sold = sold;
            f.Upgraded = upgraded;
            f.HireUnlocked = unlocked;
            f.Hired = hired;
            return f;
        }

        [Test]
        public void EachStepEndsByItsOwnActionAndByNothingElse()
        {
            TutorialController t = new TutorialController();
            TutorialFacts none = Facts(false, false, false, false, false);
            t.Start();
            Assert.AreEqual(TutorialController.Move, t.Step);
            Assert.IsFalse(t.Advance(none), "nothing done: the walk step stays");
            t.NoteMoved(0.3);
            Assert.IsFalse(t.Advance(none), "0.3 m is not yet a walk");
            t.NoteMoved(0.2);
            Assert.IsTrue(t.Advance(none));
            Assert.AreEqual(TutorialController.Dig, t.Step, "0.5 m walked ends the walk step; nobody jumps, so the jump step is passed over");
            t.NoteMoved(5.0);
            Assert.IsFalse(t.Advance(none), "walking does not end the dig step");
            Assert.IsFalse(t.Advance(none));
            Assert.IsTrue(t.Advance(Facts(true, false, false, false, false)));
            Assert.AreEqual(TutorialController.Sell, t.Step);
            Assert.IsTrue(t.Advance(Facts(true, true, false, false, false)));
            Assert.AreEqual(TutorialController.Upgrade, t.Step);
            Assert.IsTrue(t.Advance(Facts(true, true, true, false, false)));
            Assert.AreEqual(TutorialController.Unlock, t.Step);
            Assert.IsTrue(t.Advance(Facts(true, true, true, true, false)));
            Assert.AreEqual(TutorialController.Hire, t.Step);
            TutorialFacts all = Facts(true, true, true, true, true);
            Assert.IsTrue(t.Advance(all));
            Assert.AreEqual(TutorialController.Deploy, t.Step, "hiring is not placing");
            Assert.IsFalse(t.Advance(all));
            t.NoteDeployed();
            Assert.IsTrue(t.Advance(all));
            Assert.AreEqual(-1, t.Step, "the eighth step done: the tutorial is over");
            Assert.IsFalse(t.Active);
        }

        [Test]
        public void StepsAlreadyDoneArePassedInOneCall()
        {
            // A player ahead of the tutorial: dug, sold and bought before walking.
            TutorialController t = new TutorialController();
            t.Start();
            t.NoteMoved(1.0);
            Assert.IsTrue(t.Advance(Facts(true, true, true, false, false)));
            Assert.AreEqual(TutorialController.Unlock, t.Step, "move, jump, dig, sell and upgrade passed without being shown");
        }

        [Test]
        public void ASkilledPlayerIsNeverHeldAtAStep()
        {
            // The machine has no state that refuses input: a fact that holds while an earlier step is up is simply kept.
            TutorialController t = new TutorialController();
            t.Start();
            TutorialFacts later = Facts(true, true, false, false, false);
            Assert.IsFalse(t.Advance(later), "the walk step is still up (no right click yet)");
            Assert.AreEqual(TutorialController.Move, t.Step);
            t.NoteMoved(0.5);
            Assert.IsTrue(t.Advance(later));
            Assert.AreEqual(TutorialController.Upgrade, t.Step, "dig and sell were done meanwhile and are not asked again");
        }

        [Test]
        public void SkipEndsItAndNothingAdvancesAfterwards()
        {
            TutorialController t = new TutorialController();
            t.Start();
            t.Skip();
            Assert.AreEqual(-1, t.Step);
            t.NoteMoved(3.0);
            Assert.IsFalse(t.Advance(Facts(true, true, true, true, true)));
            Assert.AreEqual(-1, t.Step);
        }

        [Test]
        public void ResumeAfterLoadContinuesAtTheSavedStep()
        {
            TutorialController t = new TutorialController();
            t.Resume(TutorialController.Sell);
            Assert.AreEqual(TutorialController.Sell, t.Step);
            Assert.IsFalse(t.Advance(Facts(true, false, false, false, false)), "the sale is still owed after the load");
            Assert.IsTrue(t.Advance(Facts(true, true, false, false, false)));
            Assert.AreEqual(TutorialController.Upgrade, t.Step);
            t.Resume(-1);
            Assert.IsFalse(t.Active);
            t.Resume(99);
            Assert.AreEqual(TutorialController.Steps - 1, t.Step, "a step past the end is the last step, never an index out of range");
            t.Resume(TutorialController.Move);
            Assert.IsFalse(t.Advance(Facts(false, false, false, false, false)), "a walk made before the load does not count for this one");
            t.Resume(TutorialController.Jump);
            Assert.IsTrue(t.Advance(Facts(false, false, false, false, false)), "a saved jump step is passed over: nobody jumps any more");
            Assert.AreEqual(TutorialController.Dig, t.Step);
        }

        [Test]
        public void TheProgressFileKeepsTheStepAndOldFilesMoveOnByTwo()
        {
            int step;
            bool legacy;
            Assert.IsTrue(TutorialController.Parse(TutorialController.Format(5), out step, out legacy));
            Assert.AreEqual(5, step);
            Assert.IsFalse(legacy);
            Assert.IsTrue(TutorialController.Parse(TutorialController.Format(-1), out step, out legacy));
            Assert.AreEqual(-1, step);
            // Files of the five-step tutorial held a bare number: step k is step k + 2 now, "over" stays over.
            Assert.IsTrue(TutorialController.Parse("0", out step, out legacy));
            Assert.IsTrue(legacy);
            Assert.AreEqual(TutorialController.Dig, step);
            Assert.IsTrue(TutorialController.Parse("4\n", out step, out legacy));
            Assert.AreEqual(TutorialController.Hire, step);
            Assert.IsTrue(TutorialController.Parse("-1", out step, out legacy));
            Assert.IsTrue(legacy);
            Assert.AreEqual(-1, step);
            Assert.IsFalse(TutorialController.Parse("garbage", out step, out legacy));
            Assert.IsFalse(TutorialController.Parse(null, out step, out legacy));
            Assert.IsTrue(TutorialController.Parse("v2 42", out step, out legacy));
            Assert.AreEqual(TutorialController.Steps - 1, step);
        }

        [Test]
        public void TheLastStepIsAnOfferThatGoesAwayByItself()
        {
            TutorialController t = new TutorialController();
            TutorialFacts all = Facts(true, true, true, true, true);
            t.Resume(TutorialController.Deploy);
            t.TickOffer(TutorialController.DeployOfferSeconds - 1f);
            Assert.IsFalse(t.Advance(all));
            t.TickOffer(1.5f);
            Assert.IsTrue(t.Advance(all));
            Assert.AreEqual(-1, t.Step);
            // The timer runs only while that step is up.
            t.Resume(TutorialController.Hire);
            t.TickOffer(1000f);
            Assert.IsTrue(t.Advance(all));
            Assert.AreEqual(TutorialController.Deploy, t.Step);
        }

        [Test]
        public void TheFactsAreThoseOfTheMine()
        {
            GameWorld w = TestWorlds.New();
            TutorialFacts f = FrontEnd.ReadFacts(w);
            Assert.IsFalse(f.Dug || f.Sold || f.Upgraded || f.HireUnlocked || f.Hired, "a new mine has done nothing");
        }
    }

    public class UiCSystemPanelTests
    {
        private static EscState Behind()
        {
            // Everything that can be open at once behind the panel.
            EscState s = new EscState();
            s.TextField = true;
            s.Drag = true;
            s.Transient = true;
            s.ToolStep = true;
            s.ToolMode = true;
            s.Sheet = true;
            return s;
        }

        [Test]
        public void PanelPagesOpenBackAndClose()
        {
            SystemPanelState p = new SystemPanelState();
            Assert.IsFalse(p.Open);
            p.Show(SystemPage.Main);
            Assert.IsTrue(p.Open);
            p.Show(SystemPage.Settings);
            p.Show(SystemPage.Controls);
            p.Back();
            Assert.AreEqual(SystemPage.Settings, p.Page);
            p.Back();
            Assert.AreEqual(SystemPage.Main, p.Page);
            p.Back();
            Assert.AreEqual(SystemPage.Closed, p.Page);
            p.Back();
            Assert.AreEqual(SystemPage.Closed, p.Page, "Back on a closed panel opens nothing");
        }

        [Test]
        public void F10GoesStraightToSettingsAndAwayAgain()
        {
            SystemPanelState p = new SystemPanelState();
            p.ToggleSettings();
            Assert.AreEqual(SystemPage.Settings, p.Page);
            p.ToggleSettings();
            Assert.AreEqual(SystemPage.Closed, p.Page);
            p.Show(SystemPage.Main);
            p.ToggleSettings();
            Assert.AreEqual(SystemPage.Settings, p.Page);
            p.Show(SystemPage.Controls);
            p.ToggleSettings();
            Assert.AreEqual(SystemPage.Settings, p.Page);
        }

        [Test]
        public void EscClosesTheTopmostThingFirst()
        {
            EscState s = Behind();
            s.Confirm = true;
            Assert.AreEqual(EscTarget.Confirm, EscRouter.Route(s));
            s.Confirm = false;
            Assert.AreEqual(EscTarget.TextField, EscRouter.Route(s));
            s.TextField = false;
            Assert.AreEqual(EscTarget.Drag, EscRouter.Route(s));
            s.Drag = false;
            Assert.AreEqual(EscTarget.Transient, EscRouter.Route(s));
            s.Transient = false;
            Assert.AreEqual(EscTarget.ToolStep, EscRouter.Route(s));
            s.ToolStep = false;
            Assert.AreEqual(EscTarget.ToolMode, EscRouter.Route(s));
            s.ToolMode = false;
            Assert.AreEqual(EscTarget.Sheet, EscRouter.Route(s));
            s.Sheet = false;
            Assert.AreEqual(EscTarget.OpenPanel, EscRouter.Route(s), "with nothing else open Esc opens the panel; it never cancels orders");
        }

        [Test]
        public void WithThePanelOpenEscStaysInsideIt()
        {
            EscState s = Behind();
            s.Page = SystemPage.Controls;
            s.Confirm = true;
            Assert.AreEqual(EscTarget.PanelConfirm, EscRouter.Route(s), "a question asked from the panel is answered first");
            s.Confirm = false;
            Assert.AreEqual(EscTarget.PanelBack, EscRouter.Route(s));
            s.Page = SystemPage.Settings;
            Assert.AreEqual(EscTarget.PanelBack, EscRouter.Route(s));
            s.Page = SystemPage.Main;
            Assert.AreEqual(EscTarget.PanelClose, EscRouter.Route(s), "sheet, tool and drag behind the panel are not touched");
        }

        [Test]
        public void EveryTargetIsReachedByWalkingEscFromAFullScreen()
        {
            // Pressing Esc again and again from "everything open" visits each layer once, in order, and ends in the panel.
            EscState s = Behind();
            EscTarget[] order = { EscTarget.TextField, EscTarget.Drag, EscTarget.Transient, EscTarget.ToolStep, EscTarget.ToolMode, EscTarget.Sheet, EscTarget.OpenPanel, EscTarget.PanelClose };
            for (int i = 0; i < order.Length; i++)
            {
                EscTarget t = EscRouter.Route(s);
                Assert.AreEqual(order[i], t, "press " + (i + 1));
                switch (t)
                {
                    case EscTarget.TextField: s.TextField = false; break;
                    case EscTarget.Drag: s.Drag = false; break;
                    case EscTarget.Transient: s.Transient = false; break;
                    case EscTarget.ToolStep: s.ToolStep = false; break;
                    case EscTarget.ToolMode: s.ToolMode = false; break;
                    case EscTarget.Sheet: s.Sheet = false; break;
                    case EscTarget.OpenPanel: s.Page = SystemPage.Main; break;
                    case EscTarget.PanelClose: s.Page = SystemPage.Closed; break;
                }
            }
            Assert.AreEqual(EscTarget.OpenPanel, EscRouter.Route(s));
        }

        [Test]
        public void TheMainScreenSwallowsEscExceptForItsQuestion()
        {
            EscState s = new EscState();
            s.MainMenu = true;
            Assert.AreEqual(EscTarget.None, EscRouter.Route(s));
            s.Confirm = true;
            Assert.AreEqual(EscTarget.Confirm, EscRouter.Route(s));
        }

        [Test]
        public void ThePanelBlocksTheGamesInputButNotItsClock()
        {
            Assert.IsFalse(InputGate.GameInputBlocked(false, false, false, false));
            Assert.IsTrue(InputGate.GameInputBlocked(false, true, false, false), "walking, tools and the camera by hand are off behind the panel");
            Assert.IsTrue(InputGate.GameInputBlocked(true, false, false, false));
            Assert.IsTrue(InputGate.GameInputBlocked(false, false, true, false));
            Assert.IsTrue(InputGate.GameInputBlocked(false, false, false, true));
            Assert.IsTrue(InputGate.SimulationRuns(false, false, true), "D11 P4: the mine goes on behind the system panel");
            Assert.IsFalse(InputGate.SimulationRuns(false, true, false), "the main screen freezes it");
            Assert.IsFalse(InputGate.SimulationRuns(true, false, true), "P still pauses");
            Assert.IsTrue(InputGate.PauseKeyTaken(false, false, false));
            Assert.IsFalse(InputGate.PauseKeyTaken(true, false, false));
            Assert.IsFalse(InputGate.PauseKeyTaken(false, true, false));
        }
    }

    public class UiCKeyLabelTests
    {
        private static string ScriptPath(string name)
        {
            return Path.Combine(Application.dataPath, "DeepMinePrototype/Scripts/UI/" + name);
        }

        [Test]
        public void LabelsAreTheKeyTablesOwn()
        {
            Assert.AreEqual((int)GameAction.Count, GameKeys.Table.Length, "one row per action");
            for (int i = 0; i < GameKeys.Table.Length; i++)
            {
                GameKeys.Row row = GameKeys.Table[i];
                Assert.AreSame(row.Label, GameKeys.LabelOf(row.Action), "LabelOf returns the row's own string (" + row.Action + ")");
            }
            // The keys the tutorial and the notices draw have a label to draw.
            GameAction[] shown = { GameAction.FollowHold, GameAction.Dynamite, GameAction.FocusPlayer, GameAction.Automation };
            for (int i = 0; i < shown.Length; i++)
            {
                Assert.IsNotEmpty(GameKeys.LabelOf(shown[i]), shown[i].ToString());
            }
        }

        [Test]
        public void NoKeyCapIsWrittenAsALiteralInTheNewScreens()
        {
            // A key cap built from a quoted string would not follow a rebinding: every cap in these files takes its text
            // from GameKeys.LabelOf.
            string[] files = { "HudController.Cues.cs", "FrontEnd.System.cs", "HudController.Queue.cs" };
            for (int i = 0; i < files.Length; i++)
            {
                string text = File.ReadAllText(ScriptPath(files[i]));
                int at = 0;
                while ((at = text.IndexOf("Keycap(", at, System.StringComparison.Ordinal)) >= 0)
                {
                    int end = text.IndexOf(')', at);
                    string call = text.Substring(at, end - at);
                    Assert.IsFalse(call.Contains("\""), files[i] + ": " + call);
                    at = end;
                }
                Assert.IsFalse(text.Contains("\"Space\"") || text.Contains("\"Esc\"") || text.Contains("\"F10\""), files[i] + " names a key in a literal");
            }
            string cues = File.ReadAllText(ScriptPath("HudController.Cues.cs"));
            Assert.IsTrue(cues.Contains("GameKeys.LabelOf(action)"), "the cue caps read the table");
        }
    }

    public class UiCDeviceSettingsTests
    {
        private string dir;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Path.GetTempPath(), "deepmine_uic_tests_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            DeviceSettings.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            DeviceSettings.Reset();
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }

        [Test]
        public void ReduceMotionSwitchesDecorativeMotionOff()
        {
            Assert.IsFalse(DeviceSettings.ReduceMotion, "off by default");
            Assert.AreEqual(0.16f, DeviceSettings.Motion(0.16f));
            DeviceSettings.ReduceMotion = true;
            Assert.AreEqual(0f, DeviceSettings.Motion(0.16f), "the panel's slide, the chip's move and the refusal's dip take no time");
            DeviceSettings.ReduceMotion = false;
            Assert.AreEqual(0.16f, DeviceSettings.Motion(0.16f));
        }

        [Test]
        public void SettingsAreKeptBesideTheSavesNotInOne()
        {
            Assert.IsFalse(DeviceSettings.Load(dir), "no file yet");
            int revision = DeviceSettings.Revision;
            DeviceSettings.ReduceMotion = true;
            DeviceSettings.CameraFollow = DeviceSettings.FollowTight;
            DeviceSettings.KeyHints = KeyHints5.Focus | KeyHints5.Automation;
            DeviceSettings.HabitSessions = 2;
            Assert.Greater(DeviceSettings.Revision, revision, "a reader polling the revision sees the change");
            Assert.IsTrue(File.Exists(Path.Combine(dir, DeviceSettings.FileName)), "written when a value changes");
            DeviceSettings.Reset();
            Assert.IsFalse(DeviceSettings.ReduceMotion);
            Assert.IsTrue(DeviceSettings.Load(dir));
            Assert.IsTrue(DeviceSettings.ReduceMotion);
            Assert.AreEqual(DeviceSettings.FollowTight, DeviceSettings.CameraFollow);
            Assert.AreEqual(KeyHints5.Focus | KeyHints5.Automation, DeviceSettings.KeyHints);
            Assert.AreEqual(2, DeviceSettings.HabitSessions);
        }

        [Test]
        public void CameraFollowIsLooseNormalOrTight()
        {
            Assert.AreEqual(DeviceSettings.FollowNormal, DeviceSettings.CameraFollow);
            Assert.AreEqual(8f, DeviceSettings.FollowDampingNow, "normal is the camera's present damping");
            DeviceSettings.CameraFollow = -3;
            Assert.AreEqual(4f, DeviceSettings.FollowDampingNow);
            DeviceSettings.CameraFollow = 9;
            Assert.AreEqual(12f, DeviceSettings.FollowDampingNow);
        }

        [Test]
        public void OldSettingsStartWithAudioAndRememberIndependentVolumesIncludingMute()
        {
            File.WriteAllText(Path.Combine(dir, DeviceSettings.FileName), "{ \"version\": 1, \"cameraFollow\": 2 }");
            Assert.IsTrue(DeviceSettings.Load(dir));
            Assert.AreEqual(80, DeviceSettings.MasterVolume);
            Assert.AreEqual(85, DeviceSettings.EffectsVolume);
            Assert.AreEqual(65, DeviceSettings.AmbienceVolume);
            Assert.AreEqual(45, DeviceSettings.MusicVolume);
            int before = DeviceSettings.Revision;
            DeviceSettings.MasterVolume = 0;
            DeviceSettings.EffectsVolume = 17;
            DeviceSettings.AmbienceVolume = 36;
            DeviceSettings.MusicVolume = 0;
            DeviceSettings.MusicVolume = 0;
            Assert.AreEqual(before + 4, DeviceSettings.Revision);
            Assert.IsTrue(DeviceSettings.Load(dir));
            Assert.AreEqual(0, DeviceSettings.MasterVolume);
            Assert.AreEqual(17, DeviceSettings.EffectsVolume);
            Assert.AreEqual(36, DeviceSettings.AmbienceVolume);
            Assert.AreEqual(0, DeviceSettings.MusicVolume);
            Assert.AreEqual(DeviceSettings.FollowTight, DeviceSettings.CameraFollow);
        }

        [Test]
        public void VolumeLimitsApplyAtLoadAndWhenChanged()
        {
            File.WriteAllText(Path.Combine(dir, DeviceSettings.FileName), "{ \"masterVolume\": 140, \"effectsVolume\": -25 }");
            Assert.IsTrue(DeviceSettings.Load(dir));
            Assert.AreEqual(100, DeviceSettings.MasterVolume);
            Assert.AreEqual(0, DeviceSettings.EffectsVolume);
            DeviceSettings.AmbienceVolume = -5;
            DeviceSettings.MusicVolume = 255;
            Assert.AreEqual(0, DeviceSettings.AmbienceVolume);
            Assert.AreEqual(100, DeviceSettings.MusicVolume);
        }

        [Test]
        public void ABrokenFileLeavesTheDefaults()
        {
            File.WriteAllText(Path.Combine(dir, DeviceSettings.FileName), "{ \"cameraFollow\": 77, \"keyHints\": 4095, \"habitSessions\": -5 }");
            Assert.IsTrue(DeviceSettings.Load(dir));
            Assert.AreEqual(DeviceSettings.FollowTight, DeviceSettings.CameraFollow, "out of range is clamped");
            Assert.AreEqual(KeyHints5.All, DeviceSettings.KeyHints);
            Assert.AreEqual(0, DeviceSettings.HabitSessions);
            File.WriteAllText(Path.Combine(dir, DeviceSettings.FileName), "not json");
            Assert.IsFalse(DeviceSettings.Load(dir));
            Assert.IsFalse(DeviceSettings.ReduceMotion);
            Assert.AreEqual(DeviceSettings.FollowNormal, DeviceSettings.CameraFollow);
        }
    }

    public class UiCKeyHintTests
    {
        [Test]
        public void ACapGoesWhenItsKeyIsUsed()
        {
            KeyHintState h = new KeyHintState(KeyHints5.All, true);
            Assert.IsTrue(h.Shows(KeyHints5.Left) && h.Shows(KeyHints5.Right) && h.Shows(KeyHints5.Jump) && h.Shows(KeyHints5.Focus) && h.Shows(KeyHints5.Automation));
            Assert.IsTrue(h.Used(KeyHints5.Right, 1f));
            Assert.IsFalse(h.Shows(KeyHints5.Right));
            Assert.IsTrue(h.Shows(KeyHints5.Left), "only the key that was pressed");
            Assert.IsFalse(h.Used(KeyHints5.Right, 2f), "nothing to store the second time");
            Assert.IsTrue(h.Used(KeyHints5.Jump, 2f));
            Assert.AreEqual(KeyHints5.Left | KeyHints5.Focus | KeyHints5.Automation, h.Bits);
        }

        [Test]
        public void FAndOExpireSixtySecondsAfterTheFirstStep()
        {
            KeyHintState h = new KeyHintState(KeyHints5.All, true);
            Assert.IsFalse(h.Tick(500f, 0.1f), "no clock runs before the first step with A or D");
            h.Used(KeyHints5.Left, 100f);
            Assert.IsFalse(h.Tick(100f + KeyHintState.FocusAutoSeconds - 0.5f, 0.1f));
            Assert.IsTrue(h.Shows(KeyHints5.Focus));
            Assert.IsTrue(h.Tick(100f + KeyHintState.FocusAutoSeconds, 0.1f), "changed: to be stored");
            Assert.IsFalse(h.Shows(KeyHints5.Focus) || h.Shows(KeyHints5.Automation));
            Assert.IsTrue(h.Shows(KeyHints5.Right), "D and Space wait for their own press");
            Assert.IsTrue(h.Shows(KeyHints5.Jump));
        }

        [Test]
        public void AnOldHabitIsAnsweredOncePerSessionForTwoSeconds()
        {
            KeyHintState h = new KeyHintState(0, true);
            Assert.IsFalse(h.LeftTapped(0.25f, true), "a held A is walking");
            Assert.IsFalse(h.LeftTapped(0.1f, false), "a tap while moving is not the old automation key");
            Assert.IsTrue(h.LeftTapped(0.1f, true));
            Assert.AreEqual(KeyHints5.Automation, h.HabitKey);
            h.Tick(0f, 1.9f);
            Assert.AreEqual(KeyHints5.Automation, h.HabitKey);
            h.Tick(0f, 0.2f);
            Assert.AreEqual(0, h.HabitKey, "gone after two seconds");
            Assert.IsFalse(h.LeftTapped(0.1f, true), "once per session");
            Assert.IsTrue(h.JumpWhileAway(), "another habit has its own one time");
            Assert.AreEqual(KeyHints5.Focus, h.HabitKey);
            Assert.IsTrue(h.UpWhileWalking());
            Assert.AreEqual(KeyHints5.Jump, h.HabitKey);
            Assert.IsFalse(h.UpWhileWalking());
        }

        [Test]
        public void UsingFOrOEndsHabitAnswersForGood()
        {
            KeyHintState h = new KeyHintState(0, true);
            Assert.IsTrue(h.Used(KeyHints5.Focus, 1f), "the end of habit answers is to be stored");
            Assert.IsTrue(h.HabitsEnded);
            Assert.IsFalse(h.JumpWhileAway());
            Assert.IsFalse(h.LeftTapped(0.05f, true));
            KeyHintState off = new KeyHintState(KeyHints5.All, false);
            Assert.IsFalse(off.UpWhileWalking(), "a session past the third answers no habit");
            Assert.IsFalse(off.HabitsEnded);
        }
    }
}

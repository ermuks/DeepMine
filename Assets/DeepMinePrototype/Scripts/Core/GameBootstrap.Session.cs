using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace DeepMine
{
    public sealed partial class GameBootstrap
    {
        private SaveData ReadStartupSave()
        {
            bool resume = !TestMode && !HasArg("-dmNewGame") && !HasArg("-dmMakeSave");
            SaveData save = null;
            if (resume && HasSave)
            {
                using (StartupProfiler.Measure(ProfScope.SaveRead))
                {
                    save = SaveSystem.Read(saveDir, SaveSystem.MainSlot);
                }
            }
            // A startup prefetch of a save this session does not load (tests, other folder) is dropped here.
            SaveSystem.DiscardPrefetch();
            if (save == null && resume && HasSave)
            {
                // The files are there but neither the save nor its backup could be read: keep them, never write over them.
                ProtectUnreadableSave("read failed");
            }
            return save;
        }

        public void SaveGame()
        {
            SaveGame(false);
        }

        public void SaveGame(bool quiet)
        {
            if (saveLockReason != null)
            {
                Debug.LogWarning("[DeepMine] Save skipped, slot0 is protected (" + saveLockReason + ")");
                if (!quiet && hud != null)
                {
                    hud.ShowToast(defs.Loc.T("toast.save_locked"), Theme.Red);
                }
                return;
            }
            WriteCurrentSave(keep: false, quiet: quiet);
        }

        /// <summary>Writes the mine as it is into a file of its own; the running slot is not touched.</summary>
        public void KeepSave()
        {
            WriteCurrentSave(keep: true, quiet: false);
        }

        private void WriteCurrentSave(bool keep, bool quiet)
        {
            try
            {
                string slot = keep
                    ? SaveSystem.KeptSlot(DateTime.Now, world.Clock.Day, world.Crew.Count, world.Wallet.BalanceCents)
                    : SaveSystem.MainSlot;
                SaveSystem.WriteAtomic(saveDir, slot, SaveSystem.Capture(world, CurrentSettings()));
                if (!quiet)
                {
                    hud.ShowToast(defs.Loc.T("toast.saved"), Theme.Green);
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[DeepMine] Save failed: " + e);
                hud.ShowToast(defs.Loc.T("toast.save_failed"), Theme.Red);
            }
        }

        private SettingsSave CurrentSettings()
        {
            SettingsSave s = new SettingsSave();
            s.language = (int)language;
            s.dialogueBubbles = bubbles;
            s.autoReturn = world.Player.AutoReturnEnabled;
            s.zoomIndex = cameraCtl.ZoomIndex;
            return s;
        }

        /// <summary>
        /// slot0 could not be read or applied. Copies slot0 and its backup aside once (slot0.unreadable-&lt;time&gt;) and stops
        /// this session from writing slot0, so a silent new game can not replace the player's progress.
        /// </summary>
        private void ProtectUnreadableSave(string reason)
        {
            if (saveLockReason != null)
            { return; }
            saveLockReason = reason;
            Debug.LogError("[DeepMine] slot0 could not be loaded (" + reason + "); it is kept and this session will not save over it");
            try
            {
                string main = SaveSystem.SlotPath(saveDir, SaveSystem.MainSlot);
                string copy = SaveSystem.SlotPath(saveDir, SaveSystem.MainSlot + ".unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
                if (File.Exists(main))
                {
                    File.Copy(main, copy, false);
                }
                if (File.Exists(main + ".bak"))
                {
                    File.Copy(main + ".bak", copy + ".bak", false);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DeepMine] Unreadable save not copied: " + e.Message);
            }
        }

        public void LoadGame() => LoadSlot(SaveSystem.MainSlot);

        public void LoadKeptSave(string slot) => LoadSlot(slot);

        private void LoadSlot(string slot)
        {
            SaveData d = SaveSystem.Read(saveDir, slot);
            if (d == null)
            {
                hud.ShowToast(defs.Loc.T("toast.no_save"), Theme.Red);
                return;
            }
            InitAll(d);
            hud.ShowToast(defs.Loc.T("toast.loaded"), Theme.Green);
        }

        public void ListKeptSaves(List<SaveEntry> into)
        {
            SaveSystem.ListKept(saveDir, into);
        }

        public void DeleteKeptSave(string slot)
        {
            try
            {
                SaveSystem.DeleteKept(saveDir, slot);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DeepMine] Save not deleted: " + e.Message);
            }
        }

        public bool MenuOpen
        {
            get { return menuOpen; }
        }

        public bool HasSave => SaveSystem.Exists(saveDir, SaveSystem.MainSlot);

        private string TutorialPath
        {
            get { return Path.Combine(saveDir, "tutorial.txt"); }
        }

        /// <summary>False when this folder has never seen the tutorial. The file holds the step to resume at, or -1 once it is over.</summary>
        /// <summary>legacy: the file was written before the walk and jump steps existed; its step is already moved on by two.</summary>
        private bool ReadTutorial(out int step, out bool legacy)
        {
            step = -1;
            legacy = false;
            try
            {
                if (!File.Exists(TutorialPath))
                { return false; }
                if (!TutorialController.Parse(File.ReadAllText(TutorialPath), out step, out legacy))
                {
                    step = -1;
                }
                return true;
            }
            catch (Exception)
            {
                step = -1;
                return true;
            }
        }

        private void WriteTutorial()
        {
            if (!interactive)
            { return; }
            try
            {
                Directory.CreateDirectory(saveDir);
                File.WriteAllText(TutorialPath, TutorialController.Format(tutorialStep));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DeepMine] Tutorial progress not written: " + e.Message);
            }
        }

        public int TutorialStep
        {
            get { return tutorialStep; }
            set
            {
                if (value == tutorialStep)
                { return; }
                tutorialStep = value;
                WriteTutorial();
            }
        }

        public void StartTutorial()
        {
            hud.Panels.Close();
            TutorialStep = 0;
        }

        public void EndTutorial()
        {
            TutorialStep = -1;
        }

        public void OpenMainMenu()
        {
            if (menuOpen)
            { return; }
            SaveGame(true);
            SetMode(InteractionMode.Normal);
            cursor.HideBrush();
            menuOpen = true;
            ApplyPointerControl();
            hud.SyncFront();
        }

        public void CloseMainMenu()
        {
            if (!menuOpen)
            { return; }
            if (!HasSave) autosaveTimer = defs.Balance.autosaveSeconds;
            menuOpen = false;
            ApplyPointerControl();
            hud.SyncFront();
        }

        public void RestartGame()
        {
            try
            {
                // The mine being given up is kept once, next to the save, in case the restart was a mistake.
                if (HasSave)
                {
                    File.Copy(SaveSystem.SlotPath(saveDir, SaveSystem.MainSlot), SaveSystem.SlotPath(saveDir, SaveSystem.MainSlot + "_before_restart"), true);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DeepMine] Old save not copied before restart: " + e.Message);
            }
            menuOpen = false;
            paused = false;
            speed = 1f;
            // Starting over is the player's own choice: from here the new game may be saved again (the unreadable
            // files stay in their copies made when they failed to load).
            saveLockReason = null;
            // A tutorial under way starts over with the new mine (its later steps ask for things the new mine has not got).
            TutorialStep = TutorialController.AfterRestart(tutorialStep);
            InitAll(null);
            SaveGame(true);
            hud.ShowToast(defs.Loc.T("front.restarted"), Theme.Green);
        }

        private bool exitSaveHandled;

        private void SaveBeforeExit(bool windowClose)
        {
            if (exitSaveHandled || saveLockReason != null || world == null || cameraCtl == null || hud == null)
                return;
            if (windowClose)
            {
                // Closing the Windows player bypasses QuitGame. Never checkpoint the title's
                // preview, a scripted start or a session that has disabled automatic writes.
                if (!interactive || !AutosaveEnabled || menuOpen || HasArg("-dmNewGame") ||
                    HasArg("-dmNoMenu") || HasArg("-dmLiveShot")) return;
            }
            else if (menuOpen && !HasSave) return;

            exitSaveHandled = true;
            SaveGame(true);
        }

        private void OnApplicationQuit()
        {
            if (Application.platform == RuntimePlatform.WindowsPlayer) SaveBeforeExit(windowClose: true);
        }

        public void QuitGame()
        {
            SaveBeforeExit(windowClose: false);
            Application.Quit();
        }

        public void SetLanguage(Language l)
        {
            if (language == l) return;
            language = l;
            defs.Loc.Current = l;
            if (menuOpen && !HasSave) DeviceSettings.TitleLanguage = l;
            else if (saveLockReason == null) SaveGame(true);
            // Only the labels need rebuilding. Reloading a save here also replaces the
            // world, player and camera, even when switching languages on the title.
            hud.gameObject.SetActive(false);
            Destroy(hud.gameObject);
            hud = NewChild<HudController>("HUD");
            hud.Init(this);
            ApplyPointerControl();
        }
    }
}

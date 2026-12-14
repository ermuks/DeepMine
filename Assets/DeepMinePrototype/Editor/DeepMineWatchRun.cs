using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DeepMine.EditorTools
{
    /// <summary>
    /// Plays an automation scenario in the open editor's Game view so a person can watch it. Started from the menu
    /// Tools > Deep Mine > Watch, or by a one-word request file (Temp/dm_watch_cmd.txt) that an outside tool writes.
    /// The scenario gets a new game and its own save folder under the temp folder: the real saves are not used.
    /// Play mode stays on after the scenario ends (the game goes on with the same isolated save) until Play is pressed.
    /// </summary>
    [InitializeOnLoad]
    public static class DeepMineWatchRun
    {
        private const string EnvName = "DM_EXTRA_ARGS";
        private static readonly string RequestFile = Path.Combine("Temp", "dm_watch_cmd.txt");
        private static double nextPoll;

        static DeepMineWatchRun()
        {
            EditorApplication.update += Poll;
            EditorApplication.playModeStateChanged += OnPlayMode;
            // Scripts reload when Play ends: if the editor is not on its way into Play, a watch run is over and its
            // arguments must not reach the next ordinary Play (the state event alone was not enough).
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            { Release(); }
        }

        [MenuItem("Tools/Deep Mine/Watch/Tutorial")]
        private static void WatchTutorial()
        {
            Start("tutorial");
        }

        [MenuItem("Tools/Deep Mine/Watch/Drag Deploy")]
        private static void WatchDeploy()
        {
            Start("deploy");
        }

        [MenuItem("Tools/Deep Mine/Watch/Movement And Input")]
        private static void WatchInput()
        {
            Start("input");
        }

        [MenuItem("Tools/Deep Mine/Watch/Jump")]
        private static void WatchJump()
        {
            Start("jump");
        }

        [MenuItem("Tools/Deep Mine/Watch/Recruit And Upgrade Panels")]
        private static void WatchPanels()
        {
            Start("panels");
        }

        [MenuItem("Tools/Deep Mine/Watch/Hud And Esc Panel")]
        private static void WatchHud()
        {
            Start("hud");
        }

        private static void Poll()
        {
            if (EditorApplication.timeSinceStartup < nextPoll)
            { return; }
            nextPoll = EditorApplication.timeSinceStartup + 0.5;
            if (!File.Exists(RequestFile))
            { return; }
            string word = File.ReadAllText(RequestFile).Trim();
            File.Delete(RequestFile);
            Start(word);
        }

        private static string FlagOf(string word)
        {
            switch (word)
            {
                case "tutorial": return "-dmTutorialRun";
                case "deploy": return "-dmDeployRun";
                case "input": return "-dmInputRun";
                case "jump": return "-dmJumpShots";
                case "panels": return "-dmUiBRun";
                case "hud": return "-dmUiCRun";
                default: return null;
            }
        }

        private static void Start(string word)
        {
            string flag = FlagOf(word);
            if (flag == null)
            {
                Debug.LogWarning("[DeepMine] watch: unknown scenario '" + word + "'");
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[DeepMine] watch: leave Play mode first, then ask again (" + word + ")");
                return;
            }
            // A temp folder without spaces: the game takes the save folder argument as it is.
            string root = Path.Combine(Path.GetTempPath(), "dm_ov5", "editor_watch", word + "_" + DateTime.Now.ToString("HHmmss"));
            string save = Path.Combine(root, "save");
            string output = Path.Combine(root, "out");
            Directory.CreateDirectory(save);
            Directory.CreateDirectory(output);
            Environment.SetEnvironmentVariable(EnvName, "-dmNewGame|-dmSaveDir|" + save + "|" + flag + "|" + output);
            Debug.Log("[DeepMine] watch: " + word + " (isolated save " + save + ", results " + output + ")");
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayMode(PlayModeStateChange change)
        {
            // Back in edit mode the extra arguments go away, so the next ordinary Play is an ordinary game.
            if (change == PlayModeStateChange.EnteredEditMode || change == PlayModeStateChange.ExitingPlayMode)
            { Release(); }
        }

        [MenuItem("Tools/Deep Mine/Watch/Give Mouse And Keyboard Back")]
        private static void Release()
        {
            Environment.SetEnvironmentVariable(EnvName, null);
            // The scenarios switch the real mouse and keyboard off; the editor would keep them off after Play.
            AutomationInput.Release();
        }
    }
}

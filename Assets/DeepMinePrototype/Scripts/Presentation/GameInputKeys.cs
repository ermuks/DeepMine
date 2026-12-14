using UnityEngine.InputSystem;

namespace DeepMine
{
    public enum GameAction : byte
    {
        Point,
        RightClick,
        LeftClick,
        MiddleClick,
        Scroll,
        Pan,
        LookY,
        FocusPlayer,
        Automation,
        Cancel,
        Pause,
        QuickSave,
        QuickLoad,
        Upgrades,
        Build,
        Recruit,
        Crew,
        MapToggle,
        Log,
        Settings,
        Debug,
        CallAll,
        HideHud,
        Recall,
        ConfineCursor,
        /// <summary>Held: the view follows my miner (Space).</summary>
        FollowHold,
        /// <summary>Takes a stick of dynamite in hand: the next left click throws it (Q, or the button of the stage strip).</summary>
        Dynamite,
        Count
    }

    /// <summary>
    /// The key table (design Logs/Overhaul_v5/design/wp4a_input_motor.md 2.1). One row per action: the key it is bound to
    /// and the label shown in tips come from the same row, so a rebinding changes both.
    /// GameInput itself still lives in CameraController.cs (owned by the pixel work while this was written); Apply moves
    /// its bindings to this table and adds the look, follow and dynamite actions to its map. There are no walking or jump
    /// keys: my miner goes where the right button sends him.
    /// </summary>
    public static class GameKeys
    {
        public struct Row
        {
            public GameAction Action;
            /// <summary>Main key, as an Input System path; null for the pointer and for composites.</summary>
            public string Key;
            /// <summary>A second key doing the same, or null.</summary>
            public string AltKey;
            public string Label;

            public Row(GameAction action, string key, string altKey, string label)
            {
                Action = action;
                Key = key;
                AltKey = altKey;
                Label = label;
            }
        }

        public const string KeyA = "<Keyboard>/a";
        public const string KeyD = "<Keyboard>/d";
        public const string KeyW = "<Keyboard>/w";
        public const string KeyS = "<Keyboard>/s";
        public const string KeySpace = "<Keyboard>/space";

        public static readonly Row[] Table =
        {
            new Row(GameAction.Point, null, null, ""),
            new Row(GameAction.RightClick, "<Mouse>/rightButton", null, ""),
            new Row(GameAction.LeftClick, "<Mouse>/leftButton", null, ""),
            new Row(GameAction.MiddleClick, "<Mouse>/middleButton", null, ""),
            new Row(GameAction.Scroll, null, null, ""),
            new Row(GameAction.Pan, null, null, "↑↓←→"),
            new Row(GameAction.LookY, null, null, "W S"),
            new Row(GameAction.FocusPlayer, "<Keyboard>/v", "<Keyboard>/f", "V"),
            new Row(GameAction.Automation, "<Keyboard>/o", null, "O"),
            new Row(GameAction.Cancel, "<Keyboard>/escape", null, "Esc"),
            new Row(GameAction.Pause, "<Keyboard>/p", null, "P"),
            new Row(GameAction.QuickSave, "<Keyboard>/f5", null, "F5"),
            new Row(GameAction.QuickLoad, "<Keyboard>/f9", null, "F9"),
            new Row(GameAction.Upgrades, "<Keyboard>/u", null, "U"),
            new Row(GameAction.Build, "<Keyboard>/b", null, "B"),
            new Row(GameAction.Recruit, "<Keyboard>/r", null, "R"),
            new Row(GameAction.Crew, "<Keyboard>/e", null, "E"),
            new Row(GameAction.MapToggle, "<Keyboard>/tab", null, "Tab"),
            new Row(GameAction.Log, "<Keyboard>/l", null, "L"),
            new Row(GameAction.Settings, "<Keyboard>/f10", null, "F10"),
            new Row(GameAction.Debug, "<Keyboard>/f3", null, "F3"),
            new Row(GameAction.CallAll, "<Keyboard>/t", null, "T"),
            new Row(GameAction.HideHud, "<Keyboard>/h", null, "H"),
            new Row(GameAction.Recall, "<Keyboard>/g", null, "G"),
            new Row(GameAction.ConfineCursor, "<Keyboard>/c", null, "C"),
            new Row(GameAction.FollowHold, KeySpace, null, "Space"),
            new Row(GameAction.Dynamite, "<Keyboard>/q", null, "Q")
        };

        private static readonly string[] Labels = BuildLabels();

        private static string[] BuildLabels()
        {
            string[] labels = new string[(int)GameAction.Count];
            for (int i = 0; i < labels.Length; i++)
            {
                labels[i] = "";
            }
            for (int i = 0; i < Table.Length; i++)
            {
                labels[(int)Table[i].Action] = Table[i].Label;
            }
            return labels;
        }

        /// <summary>The key cap text of an action. A ready-made string: nothing is allocated.</summary>
        public static string LabelOf(GameAction a)
        {
            return Labels[(int)a];
        }

        public static Row RowOf(GameAction a)
        {
            for (int i = 0; i < Table.Length; i++)
            {
                if (Table[i].Action == a)
                { return Table[i]; }
            }
            return new Row(a, null, null, "");
        }

        /// <summary>The GameInput action of a row, or null for the rows GameMoveInput adds.</summary>
        public static InputAction ActionOf(GameInput input, GameAction a)
        {
            switch (a)
            {
                case GameAction.Point: return input.Point;
                case GameAction.RightClick: return input.RightClick;
                case GameAction.LeftClick: return input.LeftClick;
                case GameAction.MiddleClick: return input.MiddleClick;
                case GameAction.Scroll: return input.Scroll;
                case GameAction.Pan: return input.Pan;
                case GameAction.FocusPlayer: return input.FocusPlayer;
                case GameAction.Automation: return input.Automation;
                case GameAction.Cancel: return input.Cancel;
                case GameAction.Pause: return input.Pause;
                case GameAction.QuickSave: return input.QuickSave;
                case GameAction.QuickLoad: return input.QuickLoad;
                case GameAction.Upgrades: return input.Upgrades;
                case GameAction.Build: return input.Build;
                case GameAction.Recruit: return input.Recruit;
                case GameAction.Crew: return input.Crew;
                case GameAction.ConfineCursor: return input.ConfineCursor;
                case GameAction.MapToggle: return input.MapToggle;
                case GameAction.Log: return input.Log;
                case GameAction.Settings: return input.Settings;
                case GameAction.Debug: return input.Debug;
                case GameAction.CallAll: return input.CallAll;
                case GameAction.HideHud: return input.HideHud;
                case GameAction.Recall: return input.Recall;
            }
            return null;
        }

        private static bool IsMovementKey(string path)
        {
            return path == KeyA || path == KeyD || path == KeyW || path == KeyS || path == KeySpace;
        }

        /// <summary>
        /// Brings an action built elsewhere in line with its row: its first plain key becomes the row's key, and any binding
        /// still on A, D, W, S or Space (once walking and jumping; now looking and following, A and D left free) is switched off.
        /// </summary>
        public static void Rebind(InputAction action, Row row)
        {
            bool mainDone = false;
            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding b = action.bindings[i];
                if (b.isComposite)
                { continue; }
                if (!b.isPartOfComposite && row.Key != null && !mainDone && b.path != row.AltKey)
                {
                    mainDone = true;
                    if (b.path != row.Key)
                    {
                        action.ApplyBindingOverride(i, row.Key);
                    }
                    continue;
                }
                if (IsMovementKey(b.path))
                {
                    // An empty override path switches the binding off.
                    action.ApplyBindingOverride(i, "");
                }
            }
        }
    }

    /// <summary>
    /// What the input map really listens to, as plain text, so a check needs no Input System types: one line per table row,
    /// "Action=path path ...", built from a fresh GameInput with the table applied.
    /// </summary>
    public static class GameKeyAudit
    {
        public static string[] EffectiveBindings()
        {
            GameInput input = new GameInput();
            try
            {
                GameMoveInput move = new GameMoveInput(input);
                string[] lines = new string[GameKeys.Table.Length];
                for (int i = 0; i < lines.Length; i++)
                {
                    GameAction action = GameKeys.Table[i].Action;
                    InputAction a = GameKeys.ActionOf(input, action);
                    if (action == GameAction.FollowHold)
                    {
                        a = move.FollowHold;
                    }
                    else if (action == GameAction.Dynamite)
                    {
                        a = move.Dynamite;
                    }
                    else if (action == GameAction.LookY)
                    {
                        a = move.LookY;
                    }
                    System.Text.StringBuilder sb = new System.Text.StringBuilder();
                    sb.Append(action.ToString()).Append('=');
                    for (int k = 0; a != null && k < a.bindings.Count; k++)
                    {
                        InputBinding b = a.bindings[k];
                        if (b.isComposite || string.IsNullOrEmpty(b.effectivePath))
                        { continue; }
                        sb.Append(b.effectivePath).Append(' ');
                    }
                    lines[i] = sb.ToString().TrimEnd();
                }
                return lines;
            }
            finally
            {
                input.Map.Disable();
                input.Map.Dispose();
            }
        }
    }

    /// <summary>
    /// Looking, following and the dynamite key, added to the GameInput map, and every other action rebound to the key table.
    /// </summary>
    public sealed class GameMoveInput
    {
        /// <summary>Space held: the view follows my miner; let go, it stays where it is.</summary>
        public readonly InputAction FollowHold;
        /// <summary>Q: a stick of dynamite in hand (again: put it away).</summary>
        public readonly InputAction Dynamite;
        /// <summary>W/S: pans the free view up and down. While the view follows my miner they do nothing (and never move the miner).</summary>
        public readonly InputAction LookY;

        public GameMoveInput(GameInput input)
        {
            // Actions can only be added to a map that is switched off.
            input.Map.Disable();
            for (int i = 0; i < GameKeys.Table.Length; i++)
            {
                InputAction a = GameKeys.ActionOf(input, GameKeys.Table[i].Action);
                if (a != null)
                {
                    GameKeys.Rebind(a, GameKeys.Table[i]);
                }
            }
            FollowHold = input.Map.AddAction("FollowHold", InputActionType.Button, GameKeys.RowOf(GameAction.FollowHold).Key);
            Dynamite = input.Map.AddAction("Dynamite", InputActionType.Button, GameKeys.RowOf(GameAction.Dynamite).Key);
            LookY = input.Map.AddAction("LookY", InputActionType.Value);
            LookY.AddCompositeBinding("1DAxis").With("Negative", GameKeys.KeyS).With("Positive", GameKeys.KeyW);
            input.Map.Enable();
        }
    }
}

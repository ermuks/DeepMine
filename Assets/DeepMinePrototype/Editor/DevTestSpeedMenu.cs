using UnityEditor;
using UnityEngine;

namespace DeepMine.EditorTools
{
    /// <summary>
    /// Tools > DevTest > Speed x1 .. x10: sets the game speed of the game playing in the editor, whatever the game speed
    /// skill has unlocked. A speed above the unlocked one is booked as developer use (GameBootstrap.SetSpeed). Only in
    /// play mode; the speed now in use carries the check mark.
    /// </summary>
    public static class DevTestSpeedMenu
    {
        private const string Root = "Tools/DevTest/Speed x";
        private const int Priority = 2000;

        [MenuItem(Root + "1", false, Priority + 1)]
        private static void Speed1()
        {
            Set(1);
        }

        [MenuItem(Root + "2", false, Priority + 2)]
        private static void Speed2()
        {
            Set(2);
        }

        [MenuItem(Root + "3", false, Priority + 3)]
        private static void Speed3()
        {
            Set(3);
        }

        [MenuItem(Root + "4", false, Priority + 4)]
        private static void Speed4()
        {
            Set(4);
        }

        [MenuItem(Root + "5", false, Priority + 5)]
        private static void Speed5()
        {
            Set(5);
        }

        [MenuItem(Root + "6", false, Priority + 6)]
        private static void Speed6()
        {
            Set(6);
        }

        [MenuItem(Root + "7", false, Priority + 7)]
        private static void Speed7()
        {
            Set(7);
        }

        [MenuItem(Root + "8", false, Priority + 8)]
        private static void Speed8()
        {
            Set(8);
        }

        [MenuItem(Root + "9", false, Priority + 9)]
        private static void Speed9()
        {
            Set(9);
        }

        [MenuItem(Root + "10", false, Priority + 10)]
        private static void Speed10()
        {
            Set(10);
        }

        [MenuItem(Root + "1", true)]
        private static bool Can1()
        {
            return Can(1);
        }

        [MenuItem(Root + "2", true)]
        private static bool Can2()
        {
            return Can(2);
        }

        [MenuItem(Root + "3", true)]
        private static bool Can3()
        {
            return Can(3);
        }

        [MenuItem(Root + "4", true)]
        private static bool Can4()
        {
            return Can(4);
        }

        [MenuItem(Root + "5", true)]
        private static bool Can5()
        {
            return Can(5);
        }

        [MenuItem(Root + "6", true)]
        private static bool Can6()
        {
            return Can(6);
        }

        [MenuItem(Root + "7", true)]
        private static bool Can7()
        {
            return Can(7);
        }

        [MenuItem(Root + "8", true)]
        private static bool Can8()
        {
            return Can(8);
        }

        [MenuItem(Root + "9", true)]
        private static bool Can9()
        {
            return Can(9);
        }

        [MenuItem(Root + "10", true)]
        private static bool Can10()
        {
            return Can(10);
        }

        private static GameBootstrap Game()
        {
            if (!EditorApplication.isPlaying)
            { return null; }
            return Object.FindFirstObjectByType<GameBootstrap>();
        }

        private static void Set(int speed)
        {
            GameBootstrap game = Game();
            if (game == null)
            {
                Debug.LogWarning("[DeepMine] DevTest speed: enter play mode first.");
                return;
            }
            game.SetSpeed(speed);
            Debug.Log("[DeepMine] DevTest speed x" + speed);
        }

        /// <summary>Enabled in play mode; also refreshes the check mark of this item.</summary>
        private static bool Can(int speed)
        {
            GameBootstrap game = Game();
            Menu.SetChecked(Root + speed, game != null && Mathf.Abs(game.SpeedMultiplier - speed) < 0.01f);
            return game != null;
        }
    }
}

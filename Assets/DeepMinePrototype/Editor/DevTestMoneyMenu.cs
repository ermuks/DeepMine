using System.Numerics;
using UnityEditor;
using UnityEngine;

namespace DeepMine.EditorTools
{
    /// <summary>Tools > DevTest > Add $1B: puts $1,000,000,000 in the wallet of the game playing in the editor. Only in play mode.</summary>
    public static class DevTestMoneyMenu
    {
        private const string Item = "Tools/DevTest/Add $1B";
        private const int Priority = 2100;
        private static readonly BigInteger OneBillionCents = new BigInteger(100000000000L);

        [MenuItem(Item, false, Priority)]
        private static void AddBillion()
        {
            GameBootstrap game = Game();
            if (game == null || game.World == null)
            {
                Debug.LogWarning("[DeepMine] DevTest money: enter play mode first.");
                return;
            }
            game.World.Wallet.Earn(OneBillionCents);
            Debug.Log("[DeepMine] DevTest money +$1B");
        }

        [MenuItem(Item, true)]
        private static bool CanAddBillion()
        {
            return Game() != null;
        }

        private static GameBootstrap Game()
        {
            if (!EditorApplication.isPlaying)
            { return null; }
            return Object.FindFirstObjectByType<GameBootstrap>();
        }
    }
}

using UnityEngine;

namespace DeepMine.EditorTools
{
    /// <summary>
    /// The clips in Art/CharacterClips were made once from the old procedural poses. They are now edited by hand, so the
    /// baker that wrote them is gone: running it again would have overwritten those edits. Only the shared constants stay.
    /// (The old baker is kept in Backups/CharacterClipRuntime_before_generic_2026-12-10.)
    /// </summary>
    public static class CharacterClipBaker
    {
        public const string ClipDir = "Assets/DeepMinePrototype/Art/CharacterClips";
        /// <summary>Struck points (facing-local rig metres from the feet): the reach cells the mining tests check.</summary>
        public static readonly Vector2[] Targets =
        {
            new Vector2(0.335f, -0.005f), new Vector2(0.43f, -0.005f), new Vector2(0.005f, -0.005f), new Vector2(0.30f, 0.45f),
            new Vector2(0.40f, 1.10f), new Vector2(0.995f, 0.895f), new Vector2(0.86f, 1.40f), new Vector2(0.005f, 1.895f)
        };
    }
}

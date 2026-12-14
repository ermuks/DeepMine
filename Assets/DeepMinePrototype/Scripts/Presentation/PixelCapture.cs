using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// Switches used only by the pixel-art review captures (-dmPixelShots). All off in play: nothing here changes what a
    /// player sees or what the simulation does.
    /// </summary>
    public static class PixelCapture
    {
        /// <summary>
        /// Draw only characters, their world marks and lifts on a flat background (terrain, sky, backdrop, buildings and
        /// effects hidden; lights kept), so positions can be read back from the picture instead of from the code's own
        /// numbers. Effects keep running so their random numbers are drawn as usual.
        /// </summary>
        public static bool Isolate;
        /// <summary>Every rig holds its rest pose (no gait, breathing, squash or offsets): motion checks see pure translation.</summary>
        public static bool RestPose;
        /// <summary>Every rig plays its idle animation whatever the body is doing, so a still crowd shows breathing only (critique X1).</summary>
        public static bool IdlePose;
        /// <summary>The flat background of an isolated capture: a colour no sprite uses.</summary>
        public static readonly Color IsolateBackground = new Color(1f, 0f, 1f, 1f);
    }
}

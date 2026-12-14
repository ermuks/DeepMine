using System.IO;
using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// The pixel size the game lays out and frames for. Normally the screen. A windowless run (-batchmode with
    /// -dmOffscreen WxH) has no screen: the main camera and the HUD draw into a texture of that size instead, so the
    /// automation pictures need no window or focus. Everything that sizes the view reads it here.
    /// </summary>
    public static class ViewSize
    {
        private static int overrideW;
        private static int overrideH;
        private static RenderTexture target;

        public static int Width
        {
            get { return overrideW > 0 ? overrideW : Screen.width; }
        }

        public static int Height
        {
            get { return overrideH > 0 ? overrideH : Screen.height; }
        }

        /// <summary>True when the view is a texture (windowless capture run), false on a real screen.</summary>
        public static bool Offscreen
        {
            get { return overrideW > 0; }
        }

        /// <summary>Reads -dmOffscreen WxH and, when given, renders the camera into a texture of that size.</summary>
        public static void Setup(Camera cam, string arg)
        {
            if (string.IsNullOrEmpty(arg) || cam == null)
            {
                return;
            }
            string[] parts = arg.Split('x');
            int w;
            int h;
            if (parts.Length != 2 || !int.TryParse(parts[0], out w) || !int.TryParse(parts[1], out h) || w < 64 || h < 64)
            {
                Debug.LogError("[DeepMine] -dmOffscreen needs WxH, got " + arg);
                return;
            }
            overrideW = w;
            overrideH = h;
            target = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            target.name = "OffscreenView";
            target.Create();
            cam.targetTexture = target;
            Debug.Log("[DeepMine] offscreen view " + w + "x" + h + " (screen " + Screen.width + "x" + Screen.height + ")");
        }

        /// <summary>Overlay canvases are not drawn into a camera texture: offscreen, the HUD becomes a camera canvas on top of everything.</summary>
        public static void AdoptCanvas(Canvas canvas, Camera cam)
        {
            if (!Offscreen || canvas == null)
            {
                return;
            }
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1f;
            canvas.sortingOrder = 32767;
        }

        /// <summary>The current view as a new texture: the screen, or offscreen the camera texture rendered now.</summary>
        public static Texture2D Grab()
        {
            if (!Offscreen)
            {
                return ScreenCapture.CaptureScreenshotAsTexture();
            }
            Camera cam = Camera.main;
            Canvas.ForceUpdateCanvases();
            if (cam != null)
            {
                cam.Render();
            }
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = target;
            Texture2D tex = new Texture2D(overrideW, overrideH, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, overrideW, overrideH), 0, 0, false);
            tex.Apply(false);
            RenderTexture.active = prev;
            return tex;
        }

        /// <summary>Writes the current view to a PNG: the screen capture on a real screen, the camera texture offscreen.</summary>
        public static void Capture(string path)
        {
            if (!Offscreen)
            {
                ScreenCapture.CaptureScreenshot(path);
                return;
            }
            Texture2D tex = Grab();
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
        }
    }
}

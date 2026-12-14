using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// A record of what the game did with input, one line per handled event (tool change, selection, pan, order, area,
    /// recall, window). Off in normal play (one bool test per event, nothing written); -dmInputProbe and -dmInputRun turn
    /// it on so a run driven by real or injected input can be checked from outside.
    /// </summary>
    public static class InputProbe
    {
        public static bool Enabled;
        public static readonly List<string> Lines = new List<string>();
        private static StreamWriter writer;

        public static void Open(string path)
        {
            Close();
            Lines.Clear();
            Enabled = true;
            if (string.IsNullOrEmpty(path))
            { return; }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            writer = new StreamWriter(path, false, new System.Text.UTF8Encoding(false));
            writer.AutoFlush = true;
        }

        public static void Close()
        {
            Enabled = false;
            if (writer != null)
            {
                writer.Dispose();
                writer = null;
            }
        }

        public static void Log(string what)
        {
            if (!Enabled)
            { return; }
            string line = Time.frameCount.ToString(CultureInfo.InvariantCulture) + "\t" + Time.realtimeSinceStartup.ToString("0.000", CultureInfo.InvariantCulture) + "\t" + what;
            Lines.Add(line);
            if (writer != null)
            {
                writer.WriteLine(line);
            }
        }

        /// <summary>How many recorded lines start with this event name (the text before the first space).</summary>
        public static int Count(string name)
        {
            int n = 0;
            for (int i = 0; i < Lines.Count; i++)
            {
                string l = Lines[i];
                int tab = l.LastIndexOf('\t');
                string body = tab >= 0 ? l.Substring(tab + 1) : l;
                if (body == name || body.StartsWith(name + " ", System.StringComparison.Ordinal))
                {
                    n++;
                }
            }
            return n;
        }

        public static string F(double v)
        {
            return v.ToString("0.00", CultureInfo.InvariantCulture);
        }
    }
}

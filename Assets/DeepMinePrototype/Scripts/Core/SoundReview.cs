using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using UnityEngine;

namespace DeepMine
{
    // Attached only by the explicit automated sound review. Read the game's own
    // listener mix, without opening a recording device or changing system volume.
    internal sealed class SoundReview : MonoBehaviour
    {
        private readonly List<string> events = new List<string>();
        private float[] stereo;
        private int frames, rate;
        private MineAudio sound;
        private volatile bool armed;
        private bool logTakes;
        internal bool CyclePassed { get; private set; }
        internal string CycleSummary { get; private set; }

        internal void StartCapture(MineAudio stage, bool takes = false)
        {
            sound = stage;
            logTakes = takes;
            frames = 0;
            events.Clear();
            rate = AudioSettings.outputSampleRate;
            stereo = new float[rate * 2 * (takes ? 24 : 90)];
            events.Add("seconds,event");
            sound.Played += Played;
            armed = true;
        }

        private void Played(string id, string clip) => Note(logTakes ? clip : id);

        internal void Note(string id)
        {
            events.Add(((double)Volatile.Read(ref frames) / rate).ToString("F3", CultureInfo.InvariantCulture) + "," + id);
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (!armed || channels <= 0)
            {
                // Remain silent during the optional long check after saving the capture.
                Array.Clear(data, 0, data.Length);
                return;
            }
            int start = frames;
            int n = Math.Min(data.Length / channels, stereo.Length / 2 - start);
            for (int i = 0; i < n; i++)
            {
                stereo[(start + i) * 2] = data[i * channels];
                stereo[(start + i) * 2 + 1] = data[i * channels + (channels > 1 ? 1 : 0)];
            }
            Volatile.Write(ref frames, start + n);
            Array.Clear(data, 0, data.Length);
        }

        // Observe actual stream cursors, including the natural break. Do not
        // seek, accelerate game time or infer synchronization from clip length.
        internal System.Collections.IEnumerator CheckMusicCycle()
        {
            var sources = sound.GetComponentsInChildren<AudioSource>();
            var keys = Array.Find(sources, s => s.clip != null && s.clip.name == "roseKeys");
            var mallet = Array.Find(sources, s => s.clip != null && s.clip.name == "roseMallet");
            CycleSummary = "Missing music stream";
            if (keys == null || mallet == null) yield break;
            double deadline = Time.realtimeSinceStartupAsDouble + 105;
            double stopped = -1;
            int worst = 0;
            CycleSummary = "Timed out waiting for the next performance";
            while (Time.realtimeSinceStartupAsDouble < deadline)
            {
                if (!keys.isPlaying && !mallet.isPlaying && stopped < 0) stopped = AudioSettings.dspTime;
                if (keys.isPlaying && mallet.isPlaying && keys.timeSamples > keys.clip.frequency)
                {
                    worst = Math.Max(worst, Math.Abs(keys.timeSamples - mallet.timeSamples));
                    if (stopped >= 0)
                    {
                        double gap = AudioSettings.dspTime - stopped - keys.time;
                        double drift = 1000.0 * worst / keys.clip.frequency;
                        CycleSummary = $"gap {gap:F2}s, max cursor difference {drift:F2}ms";
                        CyclePassed = gap >= 7.5 && gap <= 51.5 && drift <= 25;
                        yield break;
                    }
                }
                yield return null;
            }
        }

        internal bool Save(string dir)
        {
            armed = false;
            sound.Played -= Played;
            int count = Volatile.Read(ref frames);
            float peak = 0;
            using (var w = new BinaryWriter(File.Create(Path.Combine(dir, "game.wav"))))
            {
                w.Write(0x46464952); w.Write(36 + count * 4); w.Write(0x45564157);
                w.Write(0x20746d66); w.Write(16); w.Write((short)1); w.Write((short)2);
                w.Write(rate); w.Write(rate * 4); w.Write((short)4); w.Write((short)16);
                w.Write(0x61746164); w.Write(count * 4);
                for (int i = 0; i < count * 2; i++)
                {
                    peak = Mathf.Max(peak, Mathf.Abs(stereo[i]));
                    w.Write((short)Mathf.RoundToInt(Mathf.Clamp(stereo[i], -1, 1) * 32767));
                }
            }
            Note("end");
            File.WriteAllLines(Path.Combine(dir, "events.csv"), events);
            Debug.Log($"[DeepMine] Captured {count} stereo frames at {rate} Hz. Peak {peak:F4}");
            return peak > .005f && peak < 1 && count > rate;
        }
    }
}

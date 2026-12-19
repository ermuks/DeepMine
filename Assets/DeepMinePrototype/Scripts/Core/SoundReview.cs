using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using UnityEngine;

#if UNITY_EDITOR
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("DeepMine.Tests.PlayMode")]
#endif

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

        // Follow the natural wrap at normal DSP speed. A timed stop or a fresh
        // clip started after switching panels would lose the original timeline.
        internal System.Collections.IEnumerator CheckMusicCycle()
        {
            var music = Array.Find(sound.GetComponentsInChildren<AudioSource>(),
                s => s.clip != null && s.clip.name == "music");
            CyclePassed = false;
            CycleSummary = "Missing or inactive 120-second music loop";
            if (music == null || !music.loop || !music.isPlaying || Mathf.Abs(music.clip.length - 120f) > .05f)
                yield break;
            double start = AudioSettings.dspTime;
            double deadline = Time.realtimeSinceStartupAsDouble + 125;
            double expected = music.clip.length - music.time;
            float prior = music.time;
            while (AudioSettings.dspTime - start < expected + 2 && Time.realtimeSinceStartupAsDouble < deadline)
            {
                yield return null;
                if (!music.isPlaying || !music.loop || music.pitch != 1f) yield break;
                float now = music.time;
                if (prior > music.clip.length - 1 && now < 1)
                {
                    double delta = AudioSettings.dspTime - start - now - expected;
                    CycleSummary = $"Natural wrap at {music.clip.length:F2}s, clock drift {delta*1000:F0} ms";
                    CyclePassed = Math.Abs(delta) < .12;
                    yield break;
                }
                prior = now;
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

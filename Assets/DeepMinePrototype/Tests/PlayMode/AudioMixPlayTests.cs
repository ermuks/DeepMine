#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    // Opt-in listener test. Run separately with -dmSoundReview -dmMixFrames <output>.
    // SoundReview reads, then silences, the game's own mix at the AudioListener.
    public sealed class AudioMixPlayTests
    {
        [UnityTest]
        public IEnumerator DiggingAtBothSpeedsAndOpeningPanelsHasHeadroom()
        {
            string dir = GameBootstrap.Arg("-dmMixFrames");
            if (string.IsNullOrEmpty(dir))
                Assert.Ignore("Set -dmSoundReview and -dmMixFrames to measure the listener.");
            Assert.IsTrue(GameBootstrap.HasArg("-dmSoundReview") && !GameBootstrap.HasArg("-dmNoSound"));
            Directory.CreateDirectory(dir);
            bool previous = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            SoundReview recorder = null;

            // Install before the first rendered frame, when the audio clock starts the beds.
            void OnLoad(Scene scene, LoadSceneMode mode)
            {
                if (scene.name != "Main") return;
                var bootstrap = GameBootstrap.Instance;
                if (bootstrap == null) return;
                recorder = bootstrap.CameraCtl.Cam.gameObject.AddComponent<SoundReview>();
                DeviceSettings.Reset(); // In memory only, including the maximum-volume stress section.
            }

            SceneManager.sceneLoaded += OnLoad;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24 && recorder == null; ++i) yield return null;
                Assert.NotNull(recorder);
                var host = GameBootstrap.Instance;
                var stage = host.GetComponentInChildren<MineAudio>();
                Assert.NotNull(stage);
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                var w = host.World;
                if (w.StagePhase == StagePhase.Hub) w.StartStage();
                var front = host.Hud.Front;
                double dsp = AudioSettings.dspTime;
                yield return new WaitForSecondsRealtime(1.4f);
                Assert.Greater(AudioSettings.dspTime, dsp, "The audio device must be active for listener tests.");
                var music = Array.Find(stage.GetComponentsInChildren<AudioSource>(),
                    a => a.clip != null && a.clip.name == "music");
                Assert.IsTrue(music != null && music.loop && music.isPlaying && music.volume > 0, "Music bed inactive");
                int cursor = music.timeSamples;
                recorder.StartCapture(stage);
                recorder.Note("mix.idle");
                yield return new WaitForSecondsRealtime(1f);

                Assert.AreNotEqual(cursor, music.timeSamples, "Music stream did not advance");
                w.TickExploration(1);
                int dry = 0;
                foreach (var f in w.LocalFinds)
                    if (f.Side.Sign != 0 && !f.Side.Wet) dry = f.Side.Sign;
                Assert.AreNotEqual(0, dry);
                host.SetSpeed(1);
                recorder.Note("mix.dry1x");
                yield return DigSide(w, dry);
                w.Upgrades.SetLevel("economy.speed", 9);
                host.SetSpeed(10);
                Assert.AreEqual(10, host.SpeedMultiplier);
                recorder.Note("mix.wet10x");
                yield return DigSide(w, -dry);
                Assert.AreEqual(1, w.Exploration.Springs);

                recorder.Note("mix.return");
                w.Upgrades.SetLevel("crew.recruit", 1);
                w.RequestStageEnd();
                float deadline = Time.realtimeSinceStartup + 10;
                while ((!front.StageHubOpen || front.StageFading) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.IsTrue(front.StageHubOpen);
                yield return new WaitForSecondsRealtime(.65f);
                // Invoke the same button listeners as a click, including generic click fallback.
                foreach (int index in new[] { 0, 2 })
                {
                    var button = front.StageHubRect(index).GetComponent<Button>();
                    Assert.IsTrue(button.IsInteractable());
                    recorder.Note(index == 0 ? "mix.skills" : "mix.resumes");
                    button.onClick.Invoke();
                    yield return new WaitForSecondsRealtime(.85f);
                    Assert.IsTrue(index == 0 ? front.SkillWebOpen : front.ResumesOpen);
                    recorder.Note("mix.back" + index);
                    Assert.IsTrue(front.StageBack());
                    yield return new WaitForSecondsRealtime(.65f);
                }

                // A deliberately busy second shift. Keep the normal simulation and voice limits.
                recorder.Note("mix.crew10x");
                DeviceSettings.MasterVolume = DeviceSettings.EffectsVolume = 100;
                DeviceSettings.MusicVolume = DeviceSettings.AmbienceVolume = 100;
                for (int i = 0; i < 8; ++i) DebugWorldTools.SpawnWorker(w, 4 + i * .25, 0);
                w.Upgrades.SetLevel("player.dynamite", 1);
                w.StartStage();
                host.SetSpeed(10);
                yield return new WaitForSecondsRealtime(4.5f);
                Assert.IsTrue(recorder.Save(dir), "Listener mix is silent, too short or clipped before PCM conversion.");
                CheckLevels(dir);
            }
            finally
            {
                SceneManager.sceneLoaded -= OnLoad;
                DeviceSettings.Reset();
                GameBootstrap.TestMode = previous;
            }
        }

        private static IEnumerator DigSide(GameWorld w, int direction)
        {
            int before = w.LeftVeinFinds + w.RightVeinFinds;
            for (int count = 3; count > 0; --count)
            {
                w.TickExploration(1);
                DigFind tip = default;
                foreach (var f in w.LocalFinds)
                    if (f.Side.Sign == direction && f.Side.Remaining == count) tip = f;
                Assert.AreEqual(direction, tip.Side.Sign);
                double x = (tip.X + .5) * WorldConstants.CellSize, y = (tip.Y + .5) * WorldConstants.CellSize;
                var p = w.Player;
                Assert.IsTrue(StageDigAim.Resolve(w, p, x, y, out var tx, out var ty, out _, out _, out _));
                Assert.NotNull(p.EnqueueAimedMine(tx, ty, x, y));
                float deadline = Time.realtimeSinceStartup + 6;
                while ((p.PendingCount > 0 || p.IsSwinging) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.AreEqual(before + 4 - count, w.LeftVeinFinds + w.RightVeinFinds);
            }
            yield return new WaitForSecondsRealtime(.85f);
        }

        // Read the exact stereo PCM16 written by SoundReview, aligned to its DSP-frame log.
        private static void CheckLevels(string dir)
        {
            var events = new Dictionary<string, List<string>>();
            var levels = new Dictionary<string, double>();
            var csv = new List<string> { "section,seconds,peak_dBFS,max400ms_rms_dBFS" };
            byte[] wave = File.ReadAllBytes(Path.Combine(dir, "game.wav"));
            int rate = BitConverter.ToInt32(wave, 24);
            int start = 0;
            string part = null;
            foreach (string line in File.ReadLines(Path.Combine(dir, "events.csv")))
            {
                var row = line.Split(',');
                if (row[0] == "seconds") continue;
                if (!row[1].StartsWith("mix.", StringComparison.Ordinal) && row[1] != "end")
                {
                    if (part != null) events[part].Add(row[1]);
                    continue;
                }
                int stop = Math.Min((wave.Length - 44) / 4, (int)Math.Round(double.Parse(row[0], CultureInfo.InvariantCulture) * rate));
                if (part != null)
                {
                    int window = Math.Min(stop - start, (int)(rate * .4));
                    Assert.Positive(window, part + " has no DSP frames");
                    double peak = 0, max = 0, energy = 0;
                    for (int i = start * 2; i < stop * 2; i++)
                    {
                        double v = BitConverter.ToInt16(wave, 44 + 2*i) / 32768.0;
                        peak = Math.Max(peak, Math.Abs(v));
                        energy += v * v;
                        if (i >= (start + window) * 2)
                        {
                            double old = BitConverter.ToInt16(wave, 44 + 2*(i - 2*window)) / 32768.0;
                            energy -= old * old;
                        }
                        max = Math.Max(max, energy);
                    }
                    double db = 10 * Math.Log10(max / (window*2));
                    levels.Add(part, db);
                    csv.Add(FormattableString.Invariant($"{part},{(stop-start)/(double)rate:F3},{20*Math.Log10(peak):F2},{db:F2}"));
                }
                if (row[1] == "end") break;
                start = stop;
                part = row[1].Substring(4);
                events.Add(part, new List<string>());
            }
            File.WriteAllLines(Path.Combine(dir, "levels.csv"), csv);
            foreach (string key in new[] { "skills", "resumes" })
            {
                Assert.AreEqual(1, events[key].FindAll(id => id == key).Count, key);
                CollectionAssert.DoesNotContain(events[key], "click", "Double hit on " + key);
            }
            CollectionAssert.Contains(events["dry1x"], "seam");
            Assert.IsTrue(events["wet10x"].Exists(id => id == "wet" || id == "spring"));
            Assert.IsTrue(events["crew10x"].Exists(id => id is "earth" or "sand" or "stone" or "softrock" or "ore"));
            foreach (var pair in levels)
                Assert.Greater(pair.Value, -80, pair.Key + " near silence");
            Assert.LessOrEqual(levels["wet10x"] - levels["dry1x"], 9.0, "Rapid strikes overwhelm ordinary play.");
        }
    }
}
#endif

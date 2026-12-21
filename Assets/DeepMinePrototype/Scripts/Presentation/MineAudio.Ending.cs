using UnityEngine;

namespace DeepMine
{
    public sealed partial class MineAudio
    {
        // Long, pitch-stable stereo parts sit outside the randomised mono bank.
        // Keep space for interface clicks even at the peak of the three parts.
        private AudioSource oilScore, oilFoley, oilWell;
        private bool oilPlaying, oilPaused, wellStarted;
        private float oilBlend;
        private float VoiceLevel => Effects * (oilPlaying ? .42f : 1f);

        internal static void StartOilEnding(bool pressure)
        {
            if (current != null) current.PlayOil(pressure);
        }

        internal static void StopOilEnding()
        {
            if (current != null) current.StopOil();
        }

        private void PlayOil(bool pressure)
        {
            StopOil();
            if (oilFoley == null)
            {
                oilScore = Source("Oil score");
                oilFoley = Source("Oil foley");
                oilWell = Source("Oil well");
                oilScore.priority = oilFoley.priority = oilWell.priority = 24;
                if (!GameBootstrap.HasArg("-dmEffectsOnly"))
                    oilScore.clip = Resources.Load<AudioClip>("FirstOil/FirstOilScore");
                oilFoley.clip = Resources.Load<AudioClip>("FirstOil/FirstOilFoley");
            }
            oilWell.clip = Resources.Load<AudioClip>(pressure ? "FirstOil/FirstOilPressure" : "FirstOil/FirstOilSteady");
            if (oilFoley.clip == null || oilWell.clip == null ||
                (oilScore.clip == null && !GameBootstrap.HasArg("-dmEffectsOnly")))
            {
                Debug.LogError("[DeepMine] Missing FirstOil audio");
                return;
            }
            hoverTarget = null;
            specialFrame = Time.frameCount;
            oilPlaying = true;
            revision = -1;
            SetOilLevels();
            // Start only after loading the map and clips. The first rendered
            // frame and both attacks now share the same start, even on replay.
            oilFoley.Play();
            if (oilScore.clip != null) oilScore.Play();
            Played?.Invoke("firstOil", oilFoley.clip.name);
        }

        private void StopOil()
        {
            if (!oilPlaying) return;
            if (oilFoley != null) oilFoley.Stop();
            if (oilScore != null) oilScore.Stop();
            if (oilWell != null) oilWell.Stop();
            oilPlaying = oilPaused = wellStarted = false;
            revision = -1;
        }

        private void SetOilLevels()
        {
            oilScore.volume = .55f * .0001f * DeviceSettings.MasterVolume * DeviceSettings.MusicVolume;
            oilFoley.volume = .51f * Effects;
            oilWell.volume = .35f * Effects;
        }

        private static void SyncOilPart(AudioSource part, float elapsed)
        {
            if (part.clip == null || elapsed >= part.clip.length) return;
            // The unscaled animation clock caps long frames at 50 ms. Only
            // seek after an actual stall, never chase individual DSP buffers.
            if (Mathf.Abs(part.time - elapsed) > .105f)
            {
                part.timeSamples = Mathf.RoundToInt(elapsed * part.clip.frequency);
                if (!part.isPlaying) part.Play();
            }
        }

        private void TickOilMix(float dt, bool blocked)
        {
            var front = host.Hud.Front;
            if (oilPlaying && (!front.OilEndingOpen || DeviceSettings.ReduceMotion)) StopOil();
            if (oilPlaying)
            {
                SetOilLevels();
                if (oilPaused != blocked)
                {
                    oilPaused = blocked;
                    if (blocked)
                    {
                        oilFoley.Pause();
                        oilScore.Pause();
                        oilWell.Pause();
                    }
                    else
                    {
                        oilFoley.UnPause();
                        oilScore.UnPause();
                        oilWell.UnPause();
                    }
                }
                if (!blocked)
                {
                    float t = front.OilElapsed;
                    if (!front.OilEndingFinished)
                    {
                        SyncOilPart(oilFoley, t);
                        SyncOilPart(oilScore, t);
                        if (!wellStarted && t >= OilAnimation.Land)
                        {
                            wellStarted = true;
                            oilWell.Play();
                            Played?.Invoke("firstOilWell", oilWell.clip.name);
                        }
                        if (wellStarted) SyncOilPart(oilWell, t - OilAnimation.Land);
                    }
                    // The medal stays on screen at Finish. Let its chord and
                    // resonance decay in real time without rewinding to Finish.
                    else if (!oilFoley.isPlaying) StopOil();
                }
            }

            // The 120 s office loop keeps its original playhead underneath.
            bool hold = oilPlaying && oilFoley.time < OilAnimation.Finish + .78f;
            // Exclude the cost of preparing the survey from the first fade step.
            float rate = hold ? 2.5f : oilPlaying ? .78f : 2f;
            oilBlend = Mathf.MoveTowards(oilBlend, hold ? 1f : 0f, Mathf.Min(dt, .05f) * rate);
        }
    }
}

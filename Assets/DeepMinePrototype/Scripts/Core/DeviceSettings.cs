using System;
using System.IO;
using UnityEngine;

namespace DeepMine
{
    [Serializable]
    public sealed class DeviceSettingsData
    {
        public int version = 1;
        public Language titleLanguage = Language.Korean;
        public bool reduceMotion;
        /// <summary>0 loose, 1 normal, 2 tight.</summary>
        public int cameraFollow = 1;
        public int masterVolume = 80;
        public int effectsVolume = 85;
        public int ambienceVolume = 65;
        public int musicVolume = 45;
        /// <summary>Key notices still owed to a save from before the key change (KeyHints bits).</summary>
        public int keyHints;
        /// <summary>Sessions in which an old key habit may still be answered with the new key.</summary>
        public int habitSessions;
    }

    /// <summary>
    /// Settings of this PC, not of a mine: device_settings.json beside the saves, never inside one (storyboard S7, S4b).
    /// Read once at start; written when a value changes. Static so the camera, the HUD and tests read one value.
    /// </summary>
    public static class DeviceSettings
    {
        public const string FileName = "device_settings.json";
        public const int FollowLoose = 0;
        public const int FollowNormal = 1;
        public const int FollowTight = 2;
        /// <summary>Camera damping per second for loose, normal and tight (normal is the camera's present value).</summary>
        public static readonly float[] FollowDamping = { 4f, 8f, 12f };

        private static DeviceSettingsData data = new DeviceSettingsData();
        private static string directory;
        private static bool adjustingVolume;
        private static bool volumeDirty;

        /// <summary>Goes up with every change, so a reader can poll one int instead of every value.</summary>
        public static int Revision { get; private set; }

        /// <summary>Language chosen before a first game exists. A loaded mine has its own language.</summary>
        public static Language TitleLanguage
        {
            get { return data.titleLanguage; }
            set
            {
                if (data.titleLanguage == value) return;
                data.titleLanguage = value;
                Changed();
            }
        }

        public static int MasterVolume
        {
            get { return data.masterVolume; }
            set { SetVolume(ref data.masterVolume, value); }
        }

        public static int EffectsVolume
        {
            get { return data.effectsVolume; }
            set { SetVolume(ref data.effectsVolume, value); }
        }

        public static int AmbienceVolume
        {
            get { return data.ambienceVolume; }
            set { SetVolume(ref data.ambienceVolume, value); }
        }

        public static int MusicVolume
        {
            get { return data.musicVolume; }
            set { SetVolume(ref data.musicVolume, value); }
        }

        private static void SetVolume(ref int volume, int value)
        {
            int next = Mathf.Clamp(value, 0, 100);
            if (next == volume) return;
            volume = next;
            Revision++;
            if (adjustingVolume) volumeDirty = true;
            else Save();
        }

        // Give the mixer each step of the drag, but only write the final value to disk.
        internal static void AdjustVolume(bool active)
        {
            adjustingVolume = active;
            if (!active && volumeDirty)
            {
                volumeDirty = false;
                Save();
            }
        }

        public static bool ReduceMotion
        {
            get { return data.reduceMotion; }
            set
            {
                if (data.reduceMotion == value)
                { return; }
                data.reduceMotion = value;
                Changed();
            }
        }

        public static int CameraFollow
        {
            get { return data.cameraFollow; }
            set
            {
                int v = value < FollowLoose ? FollowLoose : (value > FollowTight ? FollowTight : value);
                if (data.cameraFollow == v)
                { return; }
                data.cameraFollow = v;
                Changed();
            }
        }

        public static float FollowDampingNow
        {
            get { return FollowDamping[data.cameraFollow]; }
        }

        public static int KeyHints
        {
            get { return data.keyHints; }
            set
            {
                if (data.keyHints == value)
                { return; }
                data.keyHints = value;
                Changed();
            }
        }

        public static int HabitSessions
        {
            get { return data.habitSessions; }
            set
            {
                int v = value < 0 ? 0 : value;
                if (data.habitSessions == v)
                { return; }
                data.habitSessions = v;
                Changed();
            }
        }

        /// <summary>A decorative motion's time: nothing while "reduce motion" is on, so the result appears at once.</summary>
        public static float Motion(float seconds)
        {
            return data.reduceMotion ? 0f : seconds;
        }

        /// <summary>Reads the folder's file. False when there is none (or it cannot be read): the defaults stand.</summary>
        public static bool Load(string dir)
        {
            Reset();
            directory = dir;
            try
            {
                string path = Path.Combine(dir, FileName);
                if (!File.Exists(path))
                { return false; }
                // Overwrite initialized defaults so pre-audio settings work and an explicit 0 stays muted.
                var read = new DeviceSettingsData();
                JsonUtility.FromJsonOverwrite(File.ReadAllText(path), read);
                if ((uint)read.titleLanguage > (uint)Language.Japanese) read.titleLanguage = Language.Korean;
                read.masterVolume = Mathf.Clamp(read.masterVolume, 0, 100);
                read.effectsVolume = Mathf.Clamp(read.effectsVolume, 0, 100);
                read.ambienceVolume = Mathf.Clamp(read.ambienceVolume, 0, 100);
                read.musicVolume = Mathf.Clamp(read.musicVolume, 0, 100);
                read.cameraFollow = read.cameraFollow < FollowLoose ? FollowLoose : (read.cameraFollow > FollowTight ? FollowTight : read.cameraFollow);
                read.keyHints &= KeyHints5.All;
                read.habitSessions = read.habitSessions < 0 ? 0 : read.habitSessions;
                data = read;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DeepMine] Device settings not read: " + e.Message);
                return false;
            }
        }

        /// <summary>Defaults, bound to no folder: nothing is written until Load names one (tests, the first frames).</summary>
        public static void Reset()
        {
            directory = null;
            adjustingVolume = volumeDirty = false;
            data = new DeviceSettingsData();
            Revision++;
        }

        public static void Save()
        {
            if (string.IsNullOrEmpty(directory))
            { return; }
            try
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory, FileName), JsonUtility.ToJson(data, true));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DeepMine] Device settings not written: " + e.Message);
            }
        }

        private static void Changed()
        {
            Revision++;
            Save();
        }
    }

    /// <summary>The five key notices a save from before the key change is owed (storyboard S4b): one bit per key.</summary>
    public static class KeyHints5
    {
        public const int Left = 1;
        public const int Right = 2;
        public const int Jump = 4;
        public const int Focus = 8;
        public const int Automation = 16;
        public const int All = 31;
        public const int HabitSessionsAtMigration = 3;
    }
}

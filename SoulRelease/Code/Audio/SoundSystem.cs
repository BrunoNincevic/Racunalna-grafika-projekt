using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using SoulRelease.Data;
using SoulRelease.Presentation;

namespace SoulRelease.Audio
{
    /// <summary>
    /// Plays the sounds named in Content/data/sounds.json. The game says Play("jump"); the file decides what
    /// that is. No sound card, or a missing file, never stops the game: it just stays quiet.
    /// </summary>
    public sealed class SoundSystem : IDisposable
    {
        /// <summary>The player's own choices on the pause screen (volumes 0-10, screen shake), kept next to the exe.</summary>
        public sealed class Settings
        {
            public int Music { get; set; } = 10;
            public int Effects { get; set; } = 10;
            /// <summary>Pause screen switch; null = use feel.json's "screenShake.enabled".</summary>
            public bool? ScreenShake { get; set; }
            /// <summary>The hero (skin) picked on the main menu; null = the "skin" of player.json.</summary>
            public string Hero { get; set; }
        }

        public void SaveUser()
        {
            try { File.WriteAllText(settingsPath, JsonSerializer.Serialize(User)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        public readonly SoundFileData Data;
        public readonly Settings User;
        /// <summary>How often each sound played, and files that are missing (for tests).</summary>
        public readonly Dictionary<string, int> Played = new();
        public readonly List<string> Missing = new();
        public string Output { get; private set; } = "none";

        private readonly Mixer mixer = new();
        private readonly Dictionary<string, Clip> clips = new();
        private readonly Dictionary<string, (double Time, int File)> last = new();
        private readonly Random rng = new();
        private readonly string settingsPath = Path.Combine(AppContext.BaseDirectory, "settings.json");
        private readonly bool silent;
        private WasapiOut device;
        private volatile bool deviceLost;
        private double time, retryAt;
        private string music, ambience;
        private float duck = 1f;

        public float Peak => mixer.Peak;

        /// <param name="silent">Runs everything but never opens the sound card (off-screen tests).</param>
        public SoundSystem(bool silent)
        {
            this.silent = silent;
            Data = GameData.Load<SoundFileData>("data/sounds.json");
            foreach (var s in Data.Sounds.Values) foreach (var f in s.Files) Load(f);
            foreach (var set in new[] { Data.Music, Data.Ambience }) foreach (var l in set.Values) if (!File.Exists(GameData.PathOf(l.File))) Missing.Add(l.File);
            try { User = JsonSerializer.Deserialize<Settings>(File.ReadAllText(settingsPath)); } catch (Exception e) when (e is IOException or JsonException) { }
            User ??= new Settings();
            mixer.Master = Data.Volume.Master;
            OpenDevice();
        }

        private void Load(string file)
        {
            if (clips.ContainsKey(file)) return;
            var path = GameData.PathOf(file);
            if (!File.Exists(path)) { clips[file] = null; Missing.Add(file); return; }
            clips[file] = new Clip(path);
        }

        private void OpenDevice()
        {
            deviceLost = false;
            if (silent) { Output = "silent test"; return; }
            try
            {
                device = new WasapiOut(AudioClientShareMode.Shared, true, 30);
                device.PlaybackStopped += (_, _) => deviceLost = true; // headphones pulled out, for example
                device.Init(mixer);
                device.Play();
                Output = "playing";
            }
            catch (Exception e) // no sound card, or it is busy: try again later
            {
                Output = "no sound: " + e.Message;
                device?.Dispose(); device = null;
                deviceLost = true;
            }
        }

        /// <summary>Every frame, with real (not game) seconds. quiet = turn the loops down (pause, boon pick).</summary>
        public void Update(float dt, bool quiet)
        {
            time += dt;
            if (deviceLost && time > retryAt) { retryAt = time + 3; device?.Dispose(); device = null; OpenDevice(); }
            float want = quiet ? 0.45f : 1f;
            if (duck != want) { duck = want; ApplyLoops(); }
            if (silent) { silentBuffer ??= new float[Mixer.Rate * 2 / 4]; int n = Math.Min(silentBuffer.Length, (int)(Mixer.Rate * dt) * 2); mixer.Read(silentBuffer, 0, n); }
        }
        private float[] silentBuffer;

        /// <summary>Plays a sound by its name in sounds.json. x (0-640) places it left or right.</summary>
        public void Play(string name, float x = PixelRenderer.Width / 2f, float pitch = 1f, float volume = 1f)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (!Data.Sounds.TryGetValue(name, out var s)) { if (!Missing.Contains(name)) Missing.Add(name); return; }
            bool before = last.TryGetValue(name, out var l);
            if (before && time - l.Time < s.Gap) return;
            if (s.Files.Length > 0)
            {
                int i = rng.Next(s.Files.Length);
                if (before && i == l.File && s.Files.Length > 1) i = (i + 1) % s.Files.Length;
                last[name] = (time, i);
                float p = s.Pitch[0] + (s.Pitch[^1] - s.Pitch[0]) * rng.NextSingle();
                float pan = Math.Clamp((x - PixelRenderer.Width / 2f) / (PixelRenderer.Width / 2f), -1f, 1f) * 0.45f;
                if (clips[s.Files[i]] is { } clip) mixer.Play(clip, s.Volume * volume * Data.Volume.Effects * User.Effects / 10f, Math.Clamp(p * pitch, 0.2f, 4f), pan);
                Played[name] = Played.GetValueOrDefault(name) + 1;
            }
            if (s.With != name) Play(s.With, x, pitch, volume);
        }

        /// <summary>Switches the looping music and background noise (names from sounds.json); null = silence.</summary>
        public void SetLoops(string musicName, string ambienceName)
        {
            if (music == musicName && ambience == ambienceName) return;
            music = musicName; ambience = ambienceName;
            ApplyLoops();
        }

        private void ApplyLoops()
        {
            Set("music", Data.Music, music, Data.Volume.Music);
            Set("ambience", Data.Ambience, ambience, Data.Volume.Ambience);
            void Set(string channel, Dictionary<string, LoopData> from, string name, float volume)
            {
                string path = null; float v = 0f;
                if (name != null && from.TryGetValue(name, out var l) && File.Exists(GameData.PathOf(l.File)))
                { path = GameData.PathOf(l.File); v = l.Volume * volume * duck * User.Music / 10f; }
                mixer.SetLoop(channel, path, v);
            }
        }

        public void ChangeVolume(bool musicOne, int by)
        {
            if (musicOne) User.Music = Math.Clamp(User.Music + by, 0, 10); else User.Effects = Math.Clamp(User.Effects + by, 0, 10);
            ApplyLoops();
            SaveUser();
        }

        public void Dispose()
        {
            device?.Dispose();
            mixer.Dispose();
        }
    }
}

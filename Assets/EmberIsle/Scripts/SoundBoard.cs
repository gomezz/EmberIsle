using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace EmberIsle
{
    /// All sound is synthesised here at startup, so the project has no audio files.
    public class SoundBoard : MonoBehaviour
    {
        const int Rate = 32000;
        public static SoundBoard Instance { get; private set; }

        public PlayerController player;
        public PlayerVisual playerVisual;

        public float MusicVolume
        {
            get => PlayerPrefs.GetFloat("MusicVol", 0.7f);
            set { PlayerPrefs.SetFloat("MusicVol", value); ApplyVolumes(); }
        }
        public float SoundVolume
        {
            get => PlayerPrefs.GetFloat("SFXVol", 0.8f);
            set { PlayerPrefs.SetFloat("SFXVol", value); ApplyVolumes(); }
        }

        AudioSource music, sea, effects, steps;
        AudioSource[] hums;
        AudioLowPassFilter[] under;
        AudioClip pickup, step, jump, land, splash, oar, knock, click, win, lose;

        void Awake()
        {
            Instance = this;
            pickup = Clip("Pickup", 0.9f, t => (Bell(t, 659f) + Bell(t - 0.08f, 988f) + Bell(t - 0.16f, 1319f)) * 0.3f);
            var low = 0f;
            // Twice-smoothed noise with a gentle swell in and out: a soft pad on grass rather than a click.
            var soft = 0f;
            step = Clip("Step", 0.16f, t =>
            {
                low += (Random.Range(-1f, 1f) - low) * 0.12f;
                soft += (low - soft) * 0.12f;
                return soft * Mathf.Sin(Mathf.Clamp01(t / 0.16f) * Mathf.PI) * 2f;
            });
            low = 0f;
            jump = Clip("Jump", 0.18f, t => Sin(t, 260f + t * 900f) * Mathf.Exp(-t * 16f) * 0.35f);
            land = Clip("Land", 0.2f, t => (Sin(t, 95f - t * 150f) + (low += (Random.Range(-1f, 1f) - low) * 0.1f)) * Mathf.Exp(-t * 24f) * 0.6f);
            // Going under: a round, muffled "ploomph" that swells in rather than snapping, then a few rising bubbles.
            low = soft = 0f;
            splash = Clip("Splash", 1.6f, t =>
            {
                var open = Mathf.Lerp(0.02f, 0.13f, Mathf.Exp(-t * 4f));
                low += (Random.Range(-1f, 1f) - low) * open;
                soft += (low - soft) * open;
                var s = soft * Mathf.SmoothStep(0f, 1f, t / 0.09f) * Mathf.Exp(-t * 2.6f) * 2.4f;
                s += Sin(t, 78f) * Mathf.SmoothStep(0f, 1f, t / 0.06f) * Mathf.Exp(-t * 7f) * 0.22f;
                foreach (var (at, hz) in new[] { (0.42f, 230f), (0.6f, 290f), (0.73f, 260f), (0.95f, 340f) })
                {
                    var b = t - at;
                    if (b > 0f && b < 0.12f) s += Mathf.Sin((hz * b + 900f * b * b) * Mathf.PI * 2f) * Mathf.Sin(b / 0.12f * Mathf.PI) * 0.05f;
                }
                return s;
            });
            low = soft = 0f;
            oar = Clip("Oar", 0.75f, t => // a slow swish through the water
            {
                low += (Random.Range(-1f, 1f) - low) * 0.2f;
                soft += (low - soft) * 0.16f;
                return soft * Mathf.Pow(Mathf.Sin(Mathf.Clamp01(t / 0.75f) * Mathf.PI), 1.6f) * 1.5f;
            });
            knock = Clip("Knock", 0.22f, t => (Sin(t, 150f) + Sin(t, 233f) * 0.4f) * Mathf.Min(1f, t * 150f) * Mathf.Exp(-t * 26f) * 0.4f); // stepping on boards
            click = Clip("Click", 0.05f, t => Sin(t, 720f) * Mathf.Exp(-t * 90f) * 0.5f);
            win = Clip("Win", 3.2f, t =>
            {
                var s = 0f;
                float[] notes = { 392f, 494f, 587f, 784f, 988f };
                for (var i = 0; i < notes.Length; i++) s += Bell((t - i * 0.16f) * 0.5f, notes[i] * 2f);
                return s * 0.24f;
            });
            lose = Clip("Lose", 2.4f, t => (Bell((t) * 0.6f, 330f) + Bell((t - 0.45f) * 0.6f, 262f) + Bell((t - 0.9f) * 0.6f, 196f)) * 0.4f);

            music = Loop("Music", Clip("Music", 32f, MusicSample, false));
            var brown = 0f;
            sea = Loop("Sea", Clip("Sea", 8f, t =>
            {
                brown = brown * 0.985f + Random.Range(-1f, 1f) * 0.06f;
                return brown * (0.55f + 0.45f * Mathf.Sin(t * Mathf.PI * 0.5f));
            }));
            under = new[] { music.gameObject.AddComponent<AudioLowPassFilter>(), sea.gameObject.AddComponent<AudioLowPassFilter>() };
            foreach (var f in under) f.enabled = false;
            effects = gameObject.AddComponent<AudioSource>();
            steps = gameObject.AddComponent<AudioSource>(); // separate, so step pitch never bends other sounds
        }

        void Start()
        {
            var loop = GameLoop.Instance;
            var hum = Clip("Hum", 2f, t => (Sin(t, 330f) + Sin(t, 495f) * 0.6f + Sin(t, 660f) * 0.3f) * (0.6f + 0.4f * Mathf.Sin(t * Mathf.PI * 2f)) * 0.2f, false);
            hums = new AudioSource[loop.Embers.Length];
            for (var i = 0; i < hums.Length; i++)
            {
                var s = hums[i] = loop.Embers[i].gameObject.AddComponent<AudioSource>();
                s.clip = hum;
                s.loop = true;
                s.spatialBlend = 1f;
                s.rolloffMode = AudioRolloffMode.Linear;
                s.minDistance = 2f;
                s.maxDistance = 24f;
                s.dopplerLevel = 0f;
                s.Play();
            }

            loop.EmberFound += e => Play(pickup, 0.9f + 0.04f * loop.Found);
            loop.StateChanged += s =>
            {
                if (s == RunState.Won) Play(win);
                if (s == RunState.Lost) Play(lose);
                ApplyVolumes();
            };
            player.Jumped += () => Play(jump, Random.Range(0.94f, 1.06f));
            player.Landed += () => Play(land, Random.Range(0.92f, 1.08f));
            player.Splashed += () => Play(splash, Random.Range(0.94f, 1.04f), 0.6f);
            var boat = FindAnyObjectByType<Boat>();
            if (boat)
            {
                boat.OarsDipped += () => Play(oar, Random.Range(0.88f, 1.08f), Random.Range(0.35f, 0.5f));
                boat.Boarded += () => Play(knock, 0.9f, 0.6f);
                boat.SteppedOut += () => Play(knock, 1.05f, 0.5f);
            }
            playerVisual.Stepped += () =>
            {
                steps.pitch = Random.Range(0.8f, 1.1f);
                steps.PlayOneShot(step, Random.Range(0.6f, 1f));
            };
            ApplyVolumes();
        }

        // Everything goes quiet and muffled for the moment you are under water.
        void Update()
        {
            var depth = player.Veil;
            foreach (var f in under)
            {
                f.enabled = depth > 0.01f;
                f.cutoffFrequency = 18000f * Mathf.Pow(0.025f, Mathf.Sqrt(depth));
            }
        }

        public void Click() => Play(click);

        void Play(AudioClip clip, float pitch = 1f, float volume = 1f)
        {
            effects.pitch = pitch;
            effects.PlayOneShot(clip, volume);
        }

        void ApplyVolumes()
        {
            var playing = GameLoop.Instance.State == RunState.Running;
            music.volume = MusicVolume * 0.5f * (GameLoop.Instance.State == RunState.Paused ? 0.5f : 1f);
            sea.volume = SoundVolume * 0.4f;
            effects.volume = SoundVolume;
            steps.volume = SoundVolume * 0.22f;
            if (hums != null) foreach (var h in hums) h.volume = playing ? SoundVolume * 0.6f : 0f;
        }

        AudioSource Loop(string label, AudioClip clip)
        {
            var s = new GameObject(label).AddComponent<AudioSource>();
            s.transform.SetParent(transform);
            s.clip = clip;
            s.loop = true;
            s.Play();
            return s;
        }

        // Four slow chords of 8 s, each fading to silence so the loop is seamless, with a sparse bell on top.
        static float MusicSample(float t)
        {
            float[][] chords =
            {
                new[] { 110f, 164.8f, 261.6f, 329.6f }, new[] { 87.3f, 174.6f, 261.6f, 349.2f },
                new[] { 130.8f, 196f, 261.6f, 392f }, new[] { 98f, 196f, 246.9f, 293.7f }
            };
            float[] melody = { 659f, 523f, 587f, 494f, 659f, 784f, 587f, 494f };
            var c = Mathf.Min((int)(t / 8f), 3);
            var local = t - c * 8f;
            var envelope = Mathf.Sin(local / 8f * Mathf.PI);
            var s = 0f;
            foreach (var f in chords[c]) s += Sin(local, f) + Sin(local, f * 1.003f) * 0.6f;
            var m = Mathf.Min((int)(t / 4f), 7);
            return s * envelope * 0.055f + Bell((t - m * 4f - 0.5f) * 0.45f, melody[m] / 0.45f) * 0.1f;
        }

        static float Sin(float t, float hz) => Mathf.Sin(t * hz * Mathf.PI * 2f);
        static float Bell(float t, float hz) => t < 0f ? 0f : (Sin(t, hz) + Sin(t, hz * 2.01f) * 0.35f) * Mathf.Exp(-t * 6f) * Mathf.Min(1f, t * 200f);

        static AudioClip Clip(string label, float seconds, Func<float, float> sample, bool fade = true)
        {
            var data = new float[(int)(seconds * Rate)];
            const int edge = Rate / 200;
            for (var i = 0; i < data.Length; i++)
            {
                var v = Mathf.Clamp(sample(i / (float)Rate), -1f, 1f);
                if (fade) v *= Mathf.Min(1f, Mathf.Min(i, data.Length - 1 - i) / (float)edge);
                data[i] = v;
            }
            var clip = AudioClip.Create(label, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}

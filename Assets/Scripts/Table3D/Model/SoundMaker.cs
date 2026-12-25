using System;

namespace Commander.Table3D
{
    /// <summary>
    /// Works out simple sounds and quiet background music, so that the game has something to hear until there are
    /// recorded ones. Every sound is a list of samples from -1 to 1 for one speaker.
    /// </summary>
    public static class SoundMaker
    {
        public const int SampleRate = 44100;

        /// <summary>Less is enough for music without high tones.</summary>
        public const int MusicSampleRate = 22050;

        private const float Loudest = 0.8f;
        private const int ChordSeconds = 8;

        // Am, F, C and G, each with a bass note, in Hz.
        private static readonly double[][] Chords =
        {
            new[] { 110, 220, 261.63, 329.63 }, new[] { 87.31, 174.61, 220, 261.63 },
            new[] { 130.81, 196, 261.63, 329.63 }, new[] { 98, 196, 246.94, 293.66 }
        };

        public static float[] Create(SoundType type)
        {
            switch (type)
            {
                case SoundType.Creature: return Make(0.45, new Tone(95, 150, 9), new Tone(190, 300, 12, 0.4), new Tone(0, 0, 40, 0.5));
                case SoundType.CreatureDamage: return Make(0.25, new Tone(170, 70, 18), new Tone(0, 0, 30, 0.8));
                case SoundType.PlayerDamage: return Make(0.6, new Tone(95, 38, 7), new Tone(140, 55, 10, 0.5), new Tone(0, 0, 16, 0.4));
                case SoundType.BoardWipe: return Make(1.8, new Tone(70, 28, 2), new Tone(0, 0, 2.2, 1.2), new Tone(110, 40, 3, 0.5));
                case SoundType.Instant: return Make(0.35, new Tone(520, 1250, 11), new Tone(1040, 2500, 16, 0.25));
                case SoundType.Sorcery: return Make(1.1, new Tone(392, 392, 4), new Tone(493.88, 493.88, 4, 0.8, 0.09), new Tone(587.33, 587.33, 3.5, 0.8, 0.18));
                default: throw new ArgumentOutOfRangeException(nameof(type));
            }
        }

        /// <summary>Slow chords whose end leads back to the beginning, so that they can be repeated without a gap.</summary>
        public static float[] CreateMusic()
        {
            var samples = new float[Chords.Length * ChordSeconds * MusicSampleRate];
            // Each chord swells while the one before it fades.
            var length = ChordSeconds * 2 * MusicSampleRate;
            for (var chord = 0; chord < Chords.Length; chord++)
            {
                foreach (var pitch in Chords[chord])
                {
                    for (var i = 0; i < length; i++)
                    {
                        var time = (double)i / MusicSampleRate;
                        var swell = Math.Sin(Math.PI * i / length);
                        var tone = Math.Sin(2 * Math.PI * pitch * time) + 0.5 * Math.Sin(2 * Math.PI * (pitch + 0.4) * time);
                        samples[(chord * ChordSeconds * MusicSampleRate + i) % samples.Length] += (float)(swell * swell * tone);
                    }
                }
            }
            return Level(samples);
        }

        /// <summary>A tone that glides from one pitch to another and fades, or noise if it has no pitch.</summary>
        private readonly struct Tone
        {
            public Tone(double from, double to, double fade, double strength = 1, double start = 0)
            {
                From = from;
                To = to;
                Fade = fade;
                Strength = strength;
                Start = start;
            }

            public double From { get; }
            public double To { get; }
            public double Fade { get; }
            public double Strength { get; }

            /// <summary>In seconds.</summary>
            public double Start { get; }
        }

        private static float[] Make(double seconds, params Tone[] tones)
        {
            const double attack = 0.005;
            const double release = 0.03;
            var samples = new float[(int)(seconds * SampleRate)];
            foreach (var tone in tones)
            {
                var random = new Random(1);
                double phase = 0, noise = 0;
                for (var i = (int)(tone.Start * SampleRate); i < samples.Length; i++)
                {
                    var time = (double)i / SampleRate - tone.Start;
                    phase += 2 * Math.PI * (tone.From + (tone.To - tone.From) * time / (seconds - tone.Start)) / SampleRate;
                    // Neighbouring samples are mixed, which makes the noise duller.
                    noise += (random.NextDouble() * 2 - 1 - noise) * 0.12;
                    var level = tone.Strength * Math.Exp(-tone.Fade * time) * Math.Min(1, time / attack) * Math.Min(1, (seconds - tone.Start - time) / release);
                    samples[i] += (float)(level * (tone.From > 0 ? Math.Sin(phase) : noise * 3));
                }
            }
            return Level(samples);
        }

        /// <summary>Makes the loudest sample equally loud in every sound.</summary>
        private static float[] Level(float[] samples)
        {
            var loudest = 0f;
            foreach (var sample in samples) loudest = Math.Max(loudest, Math.Abs(sample));
            for (var i = 0; i < samples.Length; i++) samples[i] *= Loudest / loudest;
            return samples;
        }
    }
}

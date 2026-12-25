using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Commander.Table3D
{
    /// <summary>Plays the sounds and the music, as loud as the settings say.</summary>
    internal sealed class GameAudio : IDisposable
    {
        private readonly LocalSettings _settings;
        private readonly AudioSource _music;
        private readonly AudioSource _effects;
        private readonly Dictionary<SoundType, AudioClip> _clips = new Dictionary<SoundType, AudioClip>();
        private bool _isDisposed;

        public GameAudio(LocalSettings settings, GameObject owner)
        {
            _settings = settings;
            _music = CreateSource(owner);
            _music.loop = true;
            _effects = CreateSource(owner);
            ApplyVolume();
            Load();
        }

        public void ApplyVolume() => _music.volume = _settings.MusicLoudness;

        public void Play(SoundType type)
        {
            var loudness = _settings.GetLoudness(type);
            if (loudness > 0 && _clips.TryGetValue(type, out var clip)) _effects.PlayOneShot(clip, loudness);
        }

        public void Dispose()
        {
            _isDisposed = true;
            if (_music.clip != null) Object.Destroy(_music.clip);
            foreach (var clip in _clips.Values) Object.Destroy(clip);
            Object.Destroy(_music);
            Object.Destroy(_effects);
        }

        /// <summary>The sounds are worked out in the background, because that takes a moment.</summary>
        private async void Load()
        {
            try
            {
                var types = Enum.GetValues(typeof(SoundType)).Cast<SoundType>().ToList();
                var sounds = await Task.Run(() => types.Select(SoundMaker.Create).ToList());
                if (_isDisposed) return;
                for (var i = 0; i < types.Count; i++) _clips[types[i]] = CreateClip(types[i].ToString(), sounds[i], SoundMaker.SampleRate);

                var music = await Task.Run(SoundMaker.CreateMusic);
                if (_isDisposed) return;
                _music.clip = CreateClip("Music", music, SoundMaker.MusicSampleRate);
                _music.Play();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private static AudioClip CreateClip(string name, float[] samples, int sampleRate)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioSource CreateSource(GameObject owner)
        {
            var source = owner.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0; // Equally loud wherever the camera is.
            return source;
        }
    }
}

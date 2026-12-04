using System;
using UnityEngine;

namespace Core.Settings
{
    public sealed class MasterVolumeSettings : IDisposable
    {
        private const string SaveKey = "Audio.MasterVolume";
        private bool _dirty;

        public float Volume { get; private set; }
        public event Action<float> Changed;

        public MasterVolumeSettings()
        {
            float saved = PlayerPrefs.GetFloat(SaveKey, 1f);
            Volume = float.IsNaN(saved) || float.IsInfinity(saved) ? 1f : Mathf.Clamp01(saved);
            AudioListener.volume = Volume;
        }

        public void SetVolume(float volume)
        {
            if (float.IsNaN(volume) || float.IsInfinity(volume)) return;
            volume = Mathf.Clamp01(volume);
            if (Volume == volume) return;
            Volume = volume;
            AudioListener.volume = volume;
            PlayerPrefs.SetFloat(SaveKey, volume);
            _dirty = true;
            Changed?.Invoke(volume);
        }

        public void Save()
        {
            if (!_dirty) return;
            PlayerPrefs.Save();
            _dirty = false;
        }

        public void Dispose() => Save();
    }
}

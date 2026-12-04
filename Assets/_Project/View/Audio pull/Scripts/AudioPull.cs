using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Audio;

namespace View
{    
    public class AudioPull : MonoBehaviour
    {
        [SerializeField] private AudioSource _source_PREFAB;
        
        private List<AudioSource> _availableAudioSources = new();
        private CancellationTokenSource _enabledLifetime;

        private void OnEnable() => _enabledLifetime = new CancellationTokenSource();

        private void OnDisable()
        {
            var lifetime = _enabledLifetime;
            _enabledLifetime = null;
            if (lifetime == null) return;
            lifetime.Cancel();
            lifetime.Dispose();
        }

        // clipLenght is an optional maximum, not the time a finished resource
        // must keep its source. Stop also resets AudioRandomContainer playback.
        public async Task Play(AudioResource resource, float clipLenght = 0, int? priority = null)
        {
            if (resource == null || !isActiveAndEnabled || _enabledLifetime == null) return;
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(
                _enabledLifetime.Token, destroyCancellationToken, Application.exitCancellationToken);
            var token = lifetime.Token;
            AudioSource audioSource = null;
            try
            {
                if (_availableAudioSources.Count == 0)
                {
                    AudioSource instance = Instantiate(_source_PREFAB, transform);
                    _availableAudioSources.Add(instance);
                }

                audioSource = _availableAudioSources[0];
                _availableAudioSources.Remove(audioSource);
                audioSource.Stop();
                audioSource.priority = Mathf.Clamp(priority ?? _source_PREFAB.priority, 0, 256);
                audioSource.resource = resource;
                audioSource.Play();
                float stopAt = clipLenght > 0 ? Time.time + clipLenght : float.PositiveInfinity;
                do
                {
                    await Awaitable.NextFrameAsync(token);
                }
                while (audioSource != null && audioSource.isPlaying && Time.time < stopAt);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            finally
            {
                if (audioSource != null)
                {
                    audioSource.Stop();
                    if (this != null) _availableAudioSources.Add(audioSource);
                }
            }
        }
    }
}

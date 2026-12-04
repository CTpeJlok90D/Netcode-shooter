using Core.Settings;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Zenject;

namespace UI
{
    public sealed class MasterVolumeSlider : MonoBehaviour, IEndDragHandler
    {
        [SerializeField] private Slider _slider;
        [SerializeField] private TMP_Text _label;
        private MasterVolumeSettings _settings;
        private bool _bound;

        [Inject]
        private void Construct(MasterVolumeSettings settings)
        {
            Unbind();
            _settings = settings;
            if (isActiveAndEnabled) Bind();
        }

        private void OnEnable() => Bind();
        private void OnDisable() => Unbind();

        private void Bind()
        {
            if (_bound || _settings == null) return;
            _bound = true;
            _slider.onValueChanged.AddListener(OnValueChanged);
            _settings.Changed += Refresh;
            Refresh(_settings.Volume);
        }

        private void Unbind()
        {
            if (!_bound) return;
            _bound = false;
            _slider.onValueChanged.RemoveListener(OnValueChanged);
            _settings.Changed -= Refresh;
            _settings.Save();
        }

        private void OnValueChanged(float value) => _settings.SetVolume(value);

        private void Refresh(float value)
        {
            _slider.SetValueWithoutNotify(value);
            _label.text = $"Master volume: {Mathf.RoundToInt(value * 100f)}%";
        }

        public void OnEndDrag(PointerEventData eventData) => _settings?.Save();
        private void OnApplicationPause(bool paused) { if (paused) _settings?.Save(); }
        private void OnApplicationQuit() => _settings?.Save();
    }
}

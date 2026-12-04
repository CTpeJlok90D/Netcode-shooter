using Core.Conncetion;
using Core.Matches;
using Core.Lobby;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

public sealed class RelayLoadScreen : MonoBehaviour
{
    [SerializeField] private LoadScreen _screen;
    [SerializeField] private GameObject _view;
    [SerializeField] private Button _actionButton;
    [SerializeField] private TMP_Text _actionCaption;

    private RelayConnection _relay;
    [Inject] private MatchController _match;
    private RelayConnectionState _previousState;
    private float _displayProgress;
    private float _completedTime;

    [Inject]
    private void ZInit(RelayConnection relay) => _relay = relay;

    private void Start()
    {
        _relay.Changed += Refresh;
        _match.Changed += Refresh;
        _actionButton.onClick.AddListener(OnAction);
        Refresh();
    }

    private void OnDestroy()
    {
        if (_relay != null) _relay.Changed -= Refresh;
        if (_match != null) _match.Changed -= Refresh;
        if (_actionButton != null) _actionButton.onClick.RemoveListener(OnAction);
    }

    private void Refresh()
    {
        var state = _relay.State;
        if (state == RelayConnectionState.Connected && _match.IsSpawned && _match.IsTransitioning)
        {
            _view.SetActive(true);
            _screen.SetProgressBarVisible(true);
            _actionButton.gameObject.SetActive(false);
            RenderMatchProgress();
            _previousState = state;
            return;
        }
        if (state == RelayConnectionState.Connecting)
        {
            if (_previousState != state) _displayProgress = 0f;
            _view.SetActive(true);
            _screen.SetProgressBarVisible(true);
            _actionButton.gameObject.SetActive(true);
            _actionCaption.text = "Отмена";
            RenderProgress();
        }
        else if (state == RelayConnectionState.Failed)
        {
            _view.SetActive(true);
            _screen.SetProgressBarVisible(false);
            _screen.SetText(_relay.Message);
            _actionButton.gameObject.SetActive(true);
            _actionCaption.text = "Закрыть";
        }
        else if (state == RelayConnectionState.Connected && _previousState == RelayConnectionState.Connecting)
        {
            _completedTime = 0f;
            _actionButton.gameObject.SetActive(false);
        }
        else
        {
            _view.SetActive(false);
        }
        _previousState = state;
    }

    private void Update()
    {
        if (_relay == null || !_view.activeSelf) return;
        if (_relay.State == RelayConnectionState.Connected && _match.IsSpawned && _match.IsTransitioning)
        {
            RenderMatchProgress();
            return;
        }
        if (_relay.State == RelayConnectionState.Connecting)
        {
            // Estimated progress approaches the next stage but never reaches 100% early.
            _displayProgress = Mathf.Max(_displayProgress, _relay.Progress);
            _displayProgress = Mathf.Lerp(_displayProgress, _relay.ProgressLimit,
                1f - Mathf.Exp(-Time.unscaledDeltaTime * 0.6f));
            RenderProgress();
        }
        else if (_relay.State == RelayConnectionState.Connected)
        {
            _displayProgress = Mathf.MoveTowards(_displayProgress, 1f, Time.unscaledDeltaTime * 2f);
            RenderProgress();
            if (_displayProgress >= 1f)
            {
                _completedTime += Time.unscaledDeltaTime;
                if (_completedTime >= 0.2f) _view.SetActive(false);
            }
        }
    }

    private void RenderProgress()
    {
        _screen.SetProgress(_displayProgress);
        _screen.SetText($"{_relay.Message}\n{Mathf.FloorToInt(_displayProgress * 100f)}%");
    }

    private void RenderMatchProgress()
    {
        float progress = _match.Phase == LobbyPhase.Loading ? 0.35f : _match.Phase == LobbyPhase.Preparing ? 0.8f : 0.95f;
        _screen.SetProgress(progress);
        string text = _match.Phase == LobbyPhase.Loading ? "Загрузка карты…" :
            _match.Phase == LobbyPhase.Preparing ? "Подготовка игроков…" : $"Начало через {Mathf.CeilToInt((float)_match.SecondsRemaining)}";
        _screen.SetText($"{text}\n{Mathf.FloorToInt(progress * 100)}%");
    }

    private void OnAction()
    {
        if (_relay.State == RelayConnectionState.Connecting) _relay.CancelConnection();
        else _view.SetActive(false);
    }
}

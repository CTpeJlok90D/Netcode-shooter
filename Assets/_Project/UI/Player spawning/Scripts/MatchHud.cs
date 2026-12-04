using System;
using Core.Lobby;
using Core.Matches;
using Core.Players;
using Core.PlayerSpawning;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace UI.PlayerSpawning
{
    public sealed class MatchHud : MonoBehaviour
    {
        [SerializeField] private GameObject _view;
        [SerializeField] private TMP_Text _caption;
        [SerializeField] private Button _returnButton;
        [SerializeField] private GameObject _weaponSelectionPanel;
        [Inject] private MatchController _match;
        [Inject] private LobbySession _lobby;
        [Inject] private PlayerCharacterSpawner _spawner;

        private void Start() => _returnButton.onClick.AddListener(ReturnToLobby);
        private void OnDestroy() { if (_returnButton != null) _returnButton.onClick.RemoveListener(ReturnToLobby); }
        private void ReturnToLobby() => _match.TryReturnToLobby();
        private void Update()
        {
            if (_match == null || !_match.IsSpawned) { _view.SetActive(false); return; }
            if (_weaponSelectionPanel != null && _weaponSelectionPanel.activeInHierarchy &&
                (_match.Phase == LobbyPhase.Warmup || _match.Phase == LobbyPhase.InGame))
            { _view.SetActive(false); return; }
            if (_match.Phase == LobbyPhase.Finished && _spawner.IsPostDeathUiDelayed)
            { _view.SetActive(false); return; }
            _view.SetActive(true);
            _returnButton.gameObject.SetActive(_lobby.IsLocalHost && _match.Phase == LobbyPhase.Finished);
            switch (_match.Phase)
            {
                case LobbyPhase.Warmup: _caption.text = "Разминка"; break;
                case LobbyPhase.Loading: _caption.text = "Загрузка карты…"; break;
                case LobbyPhase.Preparing: _caption.text = "Подготовка игроков…"; break;
                case LobbyPhase.Countdown: _caption.text = $"Начало через {Math.Ceiling(_match.SecondsRemaining)}"; break;
                case LobbyPhase.InGame:
                    int seconds = (int)Math.Ceiling(_match.SecondsRemaining);
                    _caption.text = _match.IsTeamMatch
                        ? $"{TeamScore()}\nДо {_match.State.KillLimit} | {seconds / 60:00}:{seconds % 60:00} | Вы: {LocalTeamName()}"
                        : $"Deathmatch  {seconds / 60:00}:{seconds % 60:00}";
                    break;
                case LobbyPhase.Finished:
                    string message = _match.State.Message.ToString();
                    _caption.text = !string.IsNullOrEmpty(message) ? message : _match.IsTeamMatch
                        ? (_match.State.HasWinner ? $"Победила {TeamName(_match.State.WinnerTeam)} команда" : "Матч завершён: ничья") + $"\n{TeamScore()}"
                        : _match.State.HasWinner ? $"Победитель: {WinnerName()}" : "Матч завершён: ничья";
                    break;
            }
        }

        private string TeamScore() => $"<color=#EF5350>Красные {_match.State.RedScore}</color> : <color=#42A5F5>{_match.State.BlueScore} Синие</color>";
        private string LocalTeamName() => _match.GetPlayerTeam(_lobby.NetworkManager.LocalClientId) switch
        {
            LobbyTeam.Red => "Красные",
            LobbyTeam.Blue => "Синие",
            _ => "—"
        };
        private static string TeamName(LobbyTeam team) => team == LobbyTeam.Red ? "красная" : "синяя";

        private string WinnerName()
        {
            foreach (var player in Player.List)
                if (player.OwnerClientId == _match.State.WinnerClientId)
                {
                    var nickname = player.GetComponent<NicknameContainer>();
                    if (nickname != null && !string.IsNullOrWhiteSpace(nickname.Nickname)) return nickname.Nickname;
                }
            return $"Player {_match.State.WinnerClientId}";
        }
    }
}

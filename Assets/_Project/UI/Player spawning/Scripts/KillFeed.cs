using System;
using AYellowpaper.SerializedCollections;
using Core.PlayersScore;
using Core.Lobby;
using Core.HealthSystem;
using UnityEngine;
using Zenject;

namespace UI.PlayerSpawning
{
    public sealed class KillFeed : MonoBehaviour
    {
        [Serializable]
        private struct WeaponIcon
        {
            public Sprite Sprite;
            [Min(0f), Tooltip("Zero uses the sprite's native width.")]
            public float Width;
        }

        [SerializeField] private KillFeedEntry _entryTemplate;
        [SerializeField] private SerializedDictionary<string, WeaponIcon> _weaponIcons = new();
        [SerializeField] private Sprite _skull;
        [SerializeField, Min(1f)] private float _skullWidth = 35f;

        [Inject] private PlayersScoreTable _scoreTable;

        private void OnEnable() => _scoreTable.PlayerDeathReported += OnPlayerDeath;

        private void OnDisable() => _scoreTable.PlayerDeathReported -= OnPlayerDeath;

        private void OnPlayerDeath(string killer, string victim, string weapon, bool selfInflicted,
            LobbyTeam killerTeam, LobbyTeam victimTeam, DeathCause cause)
        {
            _weaponIcons.TryGetValue(weapon, out WeaponIcon icon);
            Sprite sprite = selfInflicted ? _skull : icon.Sprite;
            float width = selfInflicted ? _skullWidth : icon.Width;

            KillFeedEntry entry = Instantiate(_entryTemplate, _entryTemplate.transform.parent);
            entry.transform.SetAsFirstSibling();
            entry.Show(killer, victim, weapon, sprite, width, killerTeam, victimTeam, cause);
        }
    }
}

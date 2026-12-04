using Core.Characters;
using Core.Lobby;
using Core.Matches;
using UI;
using UnityEngine;

namespace View.HealthSystem
{
    public sealed class CharacterTeamCircle : MonoBehaviour
    {
        [SerializeField] private TopdownCharacter _character;
        [SerializeField] private SpriteRenderer _circle;

        private void LateUpdate()
        {
            var team = LobbyTeam.None;
            if (_character != null && _character.IsSpawned)
            {
                var match = MatchSessionLink.For(_character.NetworkManager);
                if (match != null && match.IsSpawned)
                    team = match.GetPlayerTeam(_character.OwnerClientId);
            }
            Color color = TeamColors.For(team, Color.white);
            if (_circle.color != color) _circle.color = color;
        }
    }
}

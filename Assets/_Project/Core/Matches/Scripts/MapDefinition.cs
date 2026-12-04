using Core.Lobby;
using UnityEngine;

namespace Core.Matches
{
    [CreateAssetMenu(menuName = "Netcode Shooter/Map")]
    public sealed class MapDefinition : ScriptableObject
    {
        public LobbyMap Map;
        public string DisplayName;
        public string SceneName;
        public LobbyGameMode[] SupportedModes = { LobbyGameMode.Deathmatch, LobbyGameMode.TeamDeathmatch };

        public bool Supports(LobbyGameMode mode) => System.Array.IndexOf(SupportedModes, mode) >= 0;
    }
}

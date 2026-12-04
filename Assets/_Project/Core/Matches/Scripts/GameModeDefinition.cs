using Core.Lobby;
using UnityEngine;

namespace Core.Matches
{
    [CreateAssetMenu(menuName = "Netcode Shooter/Game Mode")]
    public sealed class GameModeDefinition : ScriptableObject
    {
        public LobbyGameMode Mode;
        [Min(1)] public int KillLimit = 30;
        [Min(1)] public float DurationSeconds = 600;
        [Min(0)] public float RespawnSeconds = 3;
        [Min(0)] public float CountdownSeconds = 3;
        [Tooltip("Allow damage to teammates during team matches. Does not affect free-for-all or warmup.")]
        public bool AllowFriendlyFire;
    }
}

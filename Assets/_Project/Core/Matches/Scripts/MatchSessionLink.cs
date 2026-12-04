using Unity.Netcode;
using UnityEngine;

namespace Core.Matches
{
    public sealed class MatchSessionLink : MonoBehaviour
    {
        [SerializeField] private MatchController _controller;
        public MatchController Controller => _controller;
        public static MatchController For(NetworkManager manager) => manager != null &&
            manager.TryGetComponent<MatchSessionLink>(out var link) ? link.Controller : null;
        public static bool AllowsCombat(NetworkManager manager)
        {
            var match = For(manager);
            return match == null || !match.IsSpawned || match.AllowsCombat;
        }
    }
}

using Unity.Netcode;
using Unity.Netcode.Custom;
using UnityEngine;
using Random = System.Random;

namespace Core.Netrandom
{
    public class NetRandom : NetworkBehaviour
    {
        private NetVariable<int> _seed;
        private static Random _random;
        private NetworkManager _subscribedManager;

        public static Random Random => _random;
        public static bool IsReady => _random != null;
        public static int Range(int min, int max) => Random.Next(min, max);
        public static float Range(float min, float max) => Random.Next((int)(min*1000), (int)(max*1000))/1000f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState() => _random = null;

        private void Awake() => _seed = new();

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            _seed.ValueChanged += OnValueChange;
            if (IsServer)
            {
                _seed.Value = UnityEngine.Random.Range(int.MinValue, int.MaxValue);
                _subscribedManager = NetworkManager;
                _subscribedManager.OnClientConnectedCallback += OnClientConnect;
            }
            // Initial network values can arrive before OnNetworkSpawn, without a change event.
            _random = new(_seed.Value);
        }

        public override void OnNetworkDespawn()
        {
            Unsubscribe();
            _random = null;
            base.OnNetworkDespawn();
        }

        public override void OnDestroy()
        {
            Unsubscribe();
            base.OnDestroy();
        }

        private void Unsubscribe()
        {
            if (_subscribedManager != null)
                _subscribedManager.OnClientConnectedCallback -= OnClientConnect;
            _subscribedManager = null;
            if (_seed != null)
                _seed.ValueChanged -= OnValueChange;
        }

        private void OnValueChange(int previousValue, int newValue) => _random = new(newValue);

        private void OnClientConnect(ulong clientId)
        {
            if (IsSpawned && IsServer)
                _seed.Value = UnityEngine.Random.Range(int.MinValue, int.MaxValue);
        }
    }
}

using Unity.Netcode;
using Unity.Netcode.Custom;
using UnityEngine;

namespace Core.Items
{
    public class Useble : NetworkBehaviour
    {
        [field: SerializeField] public UsebleView View { get; private set; }
        [field: SerializeField] public ItemType ItemType { get; private set; }

        private GameObject _owner;
        public GameObject Owner => _owner != null || IsServer ? _owner :
            (transform.parent != null && transform.parent.TryGetComponent<Core.Characters.TopdownCharacter>(out var character) ? character.gameObject : null);
        public bool IsUsing { get; private set; }

        private NetVariable<NetworkObjectReference> _ownerNet;

        public delegate void UsageListener();
        public delegate void OwnerChangedListener();
        public event UsageListener UsageHasStarted;
        public event UsageListener UsageHasEnded;
        public event OwnerChangedListener OwnerChanged;

        private void Awake()
        {
            _ownerNet = new();
        }

        private void OnEnable()
        {
            _ownerNet.ValueChanged += OnValueChange;
        }

        private void OnDisable()
        {
            _ownerNet.ValueChanged -= OnValueChange;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            _owner = _ownerNet.Value;
            IsUsing = false;
        }

        public override void OnNetworkDespawn()
        {
            IsUsing = false;
            _owner = null;
            base.OnNetworkDespawn();
        }

        private void OnValueChange(NetworkObjectReference previousValue, NetworkObjectReference newValue)
        {
            _owner = newValue;
            OwnerChanged?.Invoke();
        }

        public void StartAttack()
        {
            if (IsSpawned && IsOwner) StartAttack_RPC();
        }

        public void StopAttack()
        {
            if (IsSpawned && IsOwner) StopAttack_RPC();
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Owner)]
        private void StartAttack_RPC()
        {
            if (IsUsing) return;
            IsUsing = true;
            UsageHasStarted?.Invoke();
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Owner)]
        private void StopAttack_RPC()
        {
            if (!IsUsing) return;
            IsUsing = false;
            UsageHasEnded?.Invoke();
        }

        internal void SetOwner(NetworkObject newValue)
        {
            if (!IsServer || !IsSpawned) return;
            _owner = newValue != null ? newValue.gameObject : null;
            _ownerNet.Value = newValue;
        }
    }
}

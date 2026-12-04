using UnityEngine;
using Core.Weapons;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using Unity.Netcode;
using Core.Items;

namespace View.Items
{
    public class ItemModelLoader : MonoBehaviour
    {
        [field: SerializeField] public UsebleReference UsebleReference { get; private set; }
        [field: SerializeField] public Transform Parent { get; private set; }

        private AsyncOperationHandle<GameObject> _instanceHandle;
        private NetworkManager _manager;
        private int _loadVersion;
        private Useble _requestedUseble;
        public Useble Useble => UsebleReference != null ? UsebleReference.Value : null;

        private void OnEnable()
        {
            if (UsebleReference != null) UsebleReference.Changed += OnUsebleChange;
            SubscribeToManager();
            LoadWeapon();
        }

        private void Start()
        {
            SubscribeToManager();
            LoadWeapon();
        }

        private void SubscribeToManager()
        {
            if (_manager != null) return;
            _manager = NetworkManager.Singleton;
            if (_manager != null) _manager.OnConnectionEvent += OnConnect;
        }

        private void OnConnect(NetworkManager manager, ConnectionEventData data)
        {
            // Disconnect callbacks can run while scene references are already being torn down.
            if (data.EventType == ConnectionEvent.ClientConnected || data.EventType == ConnectionEvent.PeerConnected)
                LoadWeapon();
        }

        private void OnDisable()
        {
            if (UsebleReference != null) UsebleReference.Changed -= OnUsebleChange;
            if (_manager != null) _manager.OnConnectionEvent -= OnConnect;
            _manager = null;
            ClearModel();
        }

        private void OnDestroy() => ClearModel();

        private void ClearModel()
        {
            ++_loadVersion;
            _requestedUseble = null;
            var handle = _instanceHandle;
            _instanceHandle = default;
            if (handle.IsValid())
            {
                if (handle.Result != null) handle.Result.SetActive(false);
                Addressables.ReleaseInstance(handle);
            }
        }

        private void OnUsebleChange(Useble weapon) => LoadWeapon();

        private void LoadWeapon()
        {
            var useble = Useble;
            if (useble != null && useble == _requestedUseble) return;
            ClearModel();
            if (useble == null || useble.View == null || useble.View.ViewReference == null || Parent == null ||
                !isActiveAndEnabled || Application.exitCancellationToken.IsCancellationRequested) return;
            _requestedUseble = useble;

            var exitToken = Application.exitCancellationToken;
            int version = _loadVersion;
            var operation = Addressables.InstantiateAsync(useble.View.ViewReference, Parent);
            // Pending operations own their handle until completion. Only the current
            // successful operation transfers ownership to this component.
            operation.Completed += handle =>
            {
                if (!handle.IsValid()) return;
                if (handle.Status != AsyncOperationStatus.Succeeded)
                {
                    if (!exitToken.IsCancellationRequested && this != null && version == _loadVersion)
                    {
                        _requestedUseble = null;
                        Debug.LogException(handle.OperationException);
                    }
                    Addressables.Release(handle);
                    return;
                }
                if (exitToken.IsCancellationRequested || this == null || !isActiveAndEnabled || version != _loadVersion || useble == null || useble != Useble)
                {
                    Addressables.ReleaseInstance(handle);
                    return;
                }
                _instanceHandle = handle;
                if (handle.Result.TryGetComponent(out WeaponLocalReference reference) && useble.TryGetComponent(out Firearm weapon))
                    reference.Value = weapon;
            };
        }
    }
}

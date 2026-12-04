using UnityEngine;
using Unity.Netcode;
using Core.PlayerSpawning;
using Zenject;
using Core.Items;
using Core.Character;
using System;
using AYellowpaper.SerializedCollections;

namespace Core
{
    public class WeaponGiver : MonoBehaviour
    {
        [SerializeField] private SerializedDictionary<WeaponType, Useble> MainItems_PRFABS;
        [SerializeField] private SerializedDictionary<WeaponType, Useble> AddictionalItems_PREFABS;

        [Inject] private PlayerCharacterSpawner _playerSpawner;

        private void OnEnable()
        {
            _playerSpawner.PlayerSpawned += OnPlayerSpawn;
        }

        private void OnDisable()
        {
            _playerSpawner.PlayerSpawned -= OnPlayerSpawn;
        }

        private async void OnPlayerSpawn(SpawnConfiguration config)
        {
            using var lifetime = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken, Application.exitCancellationToken);
            var token = lifetime.Token;
            try 
            {
                var manager = NetworkManager.Singleton;
                if (manager == null || !manager.IsServer)
                {
                    return;
                }

                NetworkObject player;
                ulong playerOwner = config.playerID;

                if (config.player.TryGet(out player) == false) 
                {
                    return;
                }

                await Awaitable.NextFrameAsync(token);
                if (token.IsCancellationRequested) return;
                if (this == null || !isActiveAndEnabled || player == null || !player.IsSpawned || manager == null || !manager.IsServer || player.NetworkManager != manager) return;

                Inventory playerInventory = player.GetComponent<Inventory>();

                Transform anchor = playerInventory.Selected.transform;
                Useble mainWeapon = Core.Matches.SessionObjects.Instantiate(MainItems_PRFABS[config.mainWeapon], anchor.position, anchor.rotation, player.gameObject.scene);
                mainWeapon.NetworkObject.SpawnWithOwnership(playerOwner);
                mainWeapon.NetworkObject.TrySetParent(player);
                mainWeapon.SetOwner(player);
                

                Useble addictionalWeapon = Core.Matches.SessionObjects.Instantiate(AddictionalItems_PREFABS[config.addictionalWeapon], anchor.position, anchor.rotation, player.gameObject.scene);
                addictionalWeapon.NetworkObject.SpawnWithOwnership(playerOwner);
                addictionalWeapon.NetworkObject.TrySetParent(player);
                addictionalWeapon.SetOwner(player);

                playerInventory.MainWeapon.Reference.SetFromServer(mainWeapon.NetworkObject);
                playerInventory.Selected.SetFromServer(mainWeapon.NetworkObject);
                playerInventory.AddictionalWeapon.Reference.SetFromServer(addictionalWeapon.NetworkObject);

            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) 
            {
                Debug.LogException(ex);
            }
        }
    }
}

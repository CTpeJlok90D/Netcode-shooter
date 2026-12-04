using Core.HealthSystem;
using System;
using System.Threading;
using Unity.Netcode;
using UnityEngine;

namespace Core
{
    public class DummyRespawn : NetworkBehaviour
    {
        [SerializeField] private Health _dummy;

        [SerializeField] private float _spawnTime = 3f;

        private Health _instance;
        private CancellationTokenSource _lifetime;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            _lifetime = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken, Application.exitCancellationToken);
            Spawn();
        }

        public override void OnNetworkDespawn()
        {
            EndLifetime();
            base.OnNetworkDespawn();
        }

        public override void OnDestroy()
        {
            EndLifetime();
            base.OnDestroy();
        }

        private void EndLifetime()
        {
            if (_instance != null) _instance.Death -= OnInstanceDeath;
            _instance = null;
            var lifetime = _lifetime;
            _lifetime = null;
            if (lifetime == null) return;
            lifetime.Cancel();
            lifetime.Dispose();
        }

        private void Spawn() 
        {
            if (!IsSpawned || !IsServer || _lifetime == null || _lifetime.IsCancellationRequested) 
            {
                return;
            }

            _instance = Instantiate(_dummy, transform.position, transform.rotation);
            _instance.NetworkObject.Spawn();

            _instance.Death += OnInstanceDeath;
        }

        private async void OnInstanceDeath()
        {
            if (_lifetime == null) return;
            var token = _lifetime.Token;
            try 
            {
                await Awaitable.WaitForSecondsAsync(_spawnTime, token);
                if (!token.IsCancellationRequested) Spawn();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }
    }
}
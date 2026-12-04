using System;
using UnityEngine;

namespace Core.PlayerCharacterInput
{
    [DisallowMultipleComponent]
    public sealed class GameplayInputGate : MonoBehaviour
    {
        public bool IsBlocked { get; private set; }
        public event Action<bool> Changed;

        public void SetBlocked(bool blocked)
        {
            if (IsBlocked == blocked) return;
            IsBlocked = blocked;
            Changed?.Invoke(blocked);
        }
    }
}

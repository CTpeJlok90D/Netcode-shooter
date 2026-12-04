using System;

namespace Core.LocalUI
{
    public sealed class EscapeMenuState
    {
        public bool IsOpen { get; private set; }
        public event Action<bool> Changed;

        public void SetOpen(bool open)
        {
            if (IsOpen == open) return;
            IsOpen = open;
            Changed?.Invoke(open);
        }
    }
}

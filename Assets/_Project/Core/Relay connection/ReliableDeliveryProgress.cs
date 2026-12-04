using System;

namespace Core.Conncetion
{
    // Transport RTT can remain healthy when reliable game-state delivery has stopped.
    public sealed class ReliableDeliveryProgress
    {
        private readonly double _timeout;
        private double _lastProgress;
        private uint _lastSequence;

        public ReliableDeliveryProgress(double now, double timeout)
        {
            _lastProgress = now;
            _timeout = Math.Max(3, timeout);
        }

        public bool Observe(uint sequence, double messageAge, double now)
        {
            // Delayed/replayed packets must not make an old, draining queue look healthy.
            if (sequence == 0 || double.IsNaN(messageAge) || double.IsInfinity(messageAge) ||
                messageAge < -_timeout || messageAge >= _timeout ||
                (_lastSequence != 0 && unchecked((int)(sequence - _lastSequence)) <= 0)) return false;
            _lastSequence = sequence;
            _lastProgress = now;
            return true;
        }

        public double Age(double now) => Math.Max(0, now - _lastProgress);
        public bool HasTimedOut(double now) => Age(now) >= _timeout;
    }
}

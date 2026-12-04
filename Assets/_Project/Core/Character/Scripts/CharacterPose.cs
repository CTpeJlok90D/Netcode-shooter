using System;
using Unity.Netcode;
using UnityEngine;

namespace Core.Characters
{
    // One snapshot prevents mixing position, velocity and yaw from different network ticks.
    public struct CharacterPose : INetworkSerializable, IEquatable<CharacterPose>
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public float Yaw;
        public double SentServerTime;
        public uint Sequence;

        public bool IsValid => Sequence != 0 && Finite(Position.x) && Finite(Position.y) && Finite(Position.z) &&
            Finite(Velocity.x) && Finite(Velocity.y) && Finite(Velocity.z) && Finite(Yaw) &&
            !double.IsNaN(SentServerTime) && !double.IsInfinity(SentServerTime);

        public bool IsNewerThan(CharacterPose other) => unchecked((int)(Sequence - other.Sequence)) > 0;
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref Velocity);
            serializer.SerializeValue(ref Yaw);
            serializer.SerializeValue(ref SentServerTime);
            serializer.SerializeValue(ref Sequence);
        }

        public bool Equals(CharacterPose other) => Position.Equals(other.Position) && Velocity.Equals(other.Velocity) &&
            Yaw.Equals(other.Yaw) && SentServerTime.Equals(other.SentServerTime) && Sequence == other.Sequence;
    }
}

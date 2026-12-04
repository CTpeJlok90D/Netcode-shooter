using System;
using Unity.Netcode;

namespace Core.Lobby
{
    public enum LobbyTeam : byte { None, Red, Blue }

    public struct LobbyPlayerTeam : INetworkSerializable, IEquatable<LobbyPlayerTeam>
    {
        public ulong ClientId;
        public LobbyTeam Team;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ClientId);
            serializer.SerializeValue(ref Team);
        }

        public bool Equals(LobbyPlayerTeam other) => ClientId == other.ClientId && Team == other.Team;
        public override bool Equals(object obj) => obj is LobbyPlayerTeam other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(ClientId, Team);
    }
}

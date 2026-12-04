using System;
using Unity.Netcode;

namespace Core.Lobby
{
    public enum LobbyGameMode : byte
    {
        Deathmatch,
        TeamDeathmatch,
        CaptureTheFlag,
        CapturePoint,
        BombPlant
    }

    public enum LobbyMap : byte { City, WildWest }
    public enum LobbyPhase : byte { Warmup = 0, InGame = 1, Loading = 2, Preparing = 3, Countdown = 4, Finished = 5 }

    public struct LobbyState : INetworkSerializable, IEquatable<LobbyState>
    {
        public LobbyGameMode GameMode;
        public LobbyMap Map;
        public LobbyPhase Phase;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref GameMode);
            serializer.SerializeValue(ref Map);
            serializer.SerializeValue(ref Phase);
        }

        public bool Equals(LobbyState other) => GameMode == other.GameMode && Map == other.Map && Phase == other.Phase;
        public override bool Equals(object obj) => obj is LobbyState other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(GameMode, Map, Phase);
    }
}

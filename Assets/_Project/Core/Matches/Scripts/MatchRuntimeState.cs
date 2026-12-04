using System;
using Core.Lobby;
using Unity.Collections;
using Unity.Netcode;

namespace Core.Matches
{
    public struct MatchRuntimeState : INetworkSerializable, IEquatable<MatchRuntimeState>
    {
        public uint MatchId;
        public double Deadline;
        public bool HasWinner;
        public ulong WinnerClientId;
        public LobbyTeam WinnerTeam;
        public int RedScore;
        public int BlueScore;
        public int KillLimit;
        public FixedString128Bytes Message;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref MatchId);
            serializer.SerializeValue(ref Deadline);
            serializer.SerializeValue(ref HasWinner);
            serializer.SerializeValue(ref WinnerClientId);
            serializer.SerializeValue(ref WinnerTeam);
            serializer.SerializeValue(ref RedScore);
            serializer.SerializeValue(ref BlueScore);
            serializer.SerializeValue(ref KillLimit);
            serializer.SerializeValue(ref Message);
        }
        public bool Equals(MatchRuntimeState other) => MatchId == other.MatchId && Deadline == other.Deadline &&
            HasWinner == other.HasWinner && WinnerClientId == other.WinnerClientId && WinnerTeam == other.WinnerTeam &&
            RedScore == other.RedScore && BlueScore == other.BlueScore && KillLimit == other.KillLimit && Message.Equals(other.Message);
        public override bool Equals(object obj) => obj is MatchRuntimeState other && Equals(other);
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(MatchId); hash.Add(Deadline); hash.Add(HasWinner); hash.Add(WinnerClientId);
            hash.Add(WinnerTeam); hash.Add(RedScore); hash.Add(BlueScore); hash.Add(KillLimit); hash.Add(Message);
            return hash.ToHashCode();
        }
    }
}

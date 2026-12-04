using System;
using Unity.Netcode;

namespace Core.Lobby
{
    // Settings, roster and launch phase travel together. GameLaunched can never observe
    // the new phase with an old team assignment, even on a late join.
    public sealed class LobbySnapshot : INetworkSerializable, IEquatable<LobbySnapshot>
    {
        private LobbyState _settings;
        private LobbyPlayerTeam[] _players = Array.Empty<LobbyPlayerTeam>();

        public LobbyState Settings => _settings;
        public int PlayerCount => _players.Length;
        public LobbyPlayerTeam GetPlayer(int index) => _players[index];

        public LobbySnapshot() { }
        private LobbySnapshot(LobbyState settings, LobbyPlayerTeam[] players)
        {
            _settings = settings;
            _players = players;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref _settings);
            serializer.SerializeValue(ref _players);
        }

        public bool TryGetTeam(ulong clientId, out LobbyTeam team)
        {
            int index = FindPlayer(clientId);
            team = index >= 0 ? _players[index].Team : LobbyTeam.None;
            return index >= 0;
        }

        internal LobbySnapshot WithSettings(LobbyState settings) => new(settings, _players);

        internal LobbySnapshot WithPlayer(ulong clientId, LobbyTeam team)
        {
            int index = FindPlayer(clientId);
            if (index >= 0 && _players[index].Team == team) return this;
            var players = new LobbyPlayerTeam[_players.Length + (index < 0 ? 1 : 0)];
            Array.Copy(_players, players, _players.Length);
            players[index < 0 ? _players.Length : index] = new LobbyPlayerTeam { ClientId = clientId, Team = team };
            return new LobbySnapshot(_settings, players);
        }

        internal LobbySnapshot WithoutPlayer(ulong clientId)
        {
            int index = FindPlayer(clientId);
            if (index < 0) return this;
            var players = new LobbyPlayerTeam[_players.Length - 1];
            Array.Copy(_players, 0, players, 0, index);
            Array.Copy(_players, index + 1, players, index, players.Length - index);
            return new LobbySnapshot(_settings, players);
        }

        internal LobbySnapshot WithoutTeams()
        {
            var players = (LobbyPlayerTeam[])_players.Clone();
            for (int i = 0; i < players.Length; ++i) players[i].Team = LobbyTeam.None;
            return new LobbySnapshot(_settings, players);
        }

        internal LobbySnapshot Launch()
        {
            var players = (LobbyPlayerTeam[])_players.Clone();
            int red = Count(LobbyTeam.Red), blue = Count(LobbyTeam.Blue);
            for (int i = 0; i < players.Length; ++i)
            {
                if (_settings.GameMode == LobbyGameMode.Deathmatch) players[i].Team = LobbyTeam.None;
                else if (players[i].Team == LobbyTeam.None)
                {
                    players[i].Team = red <= blue ? LobbyTeam.Red : LobbyTeam.Blue;
                    if (players[i].Team == LobbyTeam.Red) ++red; else ++blue;
                }
            }
            var settings = _settings;
            settings.Phase = LobbyPhase.Loading;
            return new LobbySnapshot(settings, players);
        }

        internal LobbyTeam SmallerTeam() => Count(LobbyTeam.Red) <= Count(LobbyTeam.Blue) ? LobbyTeam.Red : LobbyTeam.Blue;

        public int Count(LobbyTeam team)
        {
            int count = 0;
            foreach (var player in _players) if (player.Team == team) ++count;
            return count;
        }

        private int FindPlayer(ulong clientId)
        {
            for (int i = 0; i < _players.Length; ++i) if (_players[i].ClientId == clientId) return i;
            return -1;
        }

        public bool Equals(LobbySnapshot other)
        {
            if (other == null || !_settings.Equals(other._settings) || PlayerCount != other.PlayerCount) return false;
            for (int i = 0; i < _players.Length; ++i) if (!_players[i].Equals(other._players[i])) return false;
            return true;
        }

        public override bool Equals(object obj) => obj is LobbySnapshot other && Equals(other);
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(_settings);
            foreach (var player in _players) hash.Add(player);
            return hash.ToHashCode();
        }
    }
}

using Core.Lobby;
using Core.PlayersScore;

namespace Core.Matches
{
    public sealed class TeamDeathmatchMode : IMatchMode
    {
        private readonly int _killLimit;
        private LobbyTeam _limitWinner;
        public int RedScore { get; private set; }
        public int BlueScore { get; private set; }

        public TeamDeathmatchMode(int killLimit) => _killLimit = System.Math.Max(1, killLimit);

        // Keep team points independently of the current player roster, so a
        // disconnect cannot remove earned points or change the leading team.
        public void RecordKill(LobbyTeam killer, LobbyTeam victim)
        {
            if (_limitWinner != LobbyTeam.None) return;
            if (killer == LobbyTeam.Red && victim == LobbyTeam.Blue) ++RedScore;
            else if (killer == LobbyTeam.Blue && victim == LobbyTeam.Red) ++BlueScore;
            if (RedScore >= _killLimit) _limitWinner = LobbyTeam.Red;
            else if (BlueScore >= _killLimit) _limitWinner = LobbyTeam.Blue;
        }

        public bool TryGetResult(PlayersScoreTable scores, bool timeExpired, out ulong winner, out bool hasWinner, out LobbyTeam winnerTeam)
        {
            winner = 0;
            hasWinner = false;
            winnerTeam = LobbyTeam.None;
            if (_limitWinner != LobbyTeam.None)
            {
                hasWinner = true;
                winnerTeam = _limitWinner;
                return true;
            }
            if (!timeExpired) return false;
            if (RedScore != BlueScore)
            {
                hasWinner = true;
                winnerTeam = RedScore > BlueScore ? LobbyTeam.Red : LobbyTeam.Blue;
            }
            return true;
        }
    }
}

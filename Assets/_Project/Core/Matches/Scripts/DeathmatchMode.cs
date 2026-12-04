using Core.Lobby;
using Core.PlayersScore;

namespace Core.Matches
{
    public interface IMatchMode
    {
        bool TryGetResult(PlayersScoreTable scores, bool timeExpired, out ulong winner, out bool hasWinner, out LobbyTeam winnerTeam);
    }

    public sealed class DeathmatchMode : IMatchMode
    {
        private readonly int _killLimit;
        public DeathmatchMode(int killLimit) => _killLimit = killLimit;

        public bool TryGetResult(PlayersScoreTable scores, bool timeExpired, out ulong winner, out bool hasWinner, out LobbyTeam winnerTeam)
        {
            winnerTeam = LobbyTeam.None;
            winner = 0;
            hasWinner = false;
            int best = -1;
            bool tied = false;
            for (int i = 0; i < scores.Scores.Count; ++i)
            {
                var score = scores.Scores[i];
                if (score.Kills > best) { best = score.Kills; winner = score.PlayerID; tied = false; }
                else if (score.Kills == best) tied = true;
            }
            if (!timeExpired && best < _killLimit) return false;
            hasWinner = best >= 0 && !tied;
            return true;
        }
    }
}

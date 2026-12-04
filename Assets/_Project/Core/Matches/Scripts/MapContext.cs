using Core.Lobby;
using UnityEngine;

namespace Core.Matches
{
    public sealed class MapContext : MonoBehaviour
    {
        [System.Serializable]
        private sealed class WeightedSpawnPoint
        {
            public Transform Point;
            [Min(0f), Tooltip("Relative spawn chance within this team's list. Weights 1 and 3 give 25% and 75%. Zero disables the point.")]
            public float Weight = 1f;

            public bool IsAvailable => Point != null && Point.gameObject.activeInHierarchy &&
                Weight > 0f && !float.IsNaN(Weight) && !float.IsInfinity(Weight);
        }

        [Header("Deathmatch and warmup")]
        [SerializeField] private Transform[] _spawnPoints;
        [Header("Team Deathmatch")]
        [SerializeField] private WeightedSpawnPoint[] _redTeamSpawns;
        [SerializeField] private WeightedSpawnPoint[] _blueTeamSpawns;
        public Transform[] SpawnPoints => _spawnPoints;
        public bool IsValid => _spawnPoints != null && _spawnPoints.Length > 0 &&
            System.Array.TrueForAll(_spawnPoints, point => point != null);

        public bool IsValidFor(LobbyGameMode mode) => mode == LobbyGameMode.TeamDeathmatch
            ? HasAvailablePoints(_redTeamSpawns) && HasAvailablePoints(_blueTeamSpawns)
            : IsValid;

        private static bool HasAvailablePoints(WeightedSpawnPoint[] points)
        {
            if (points != null)
                foreach (var point in points)
                    if (point != null && point.IsAvailable) return true;
            return false;
        }

        public Transform GetSpawnPoint(LobbyTeam team)
        {
            // MatchController supplies a team only for an active TDM match;
            // free-for-all and warmup keep using their original spawn list.
            if (team != LobbyTeam.Red && team != LobbyTeam.Blue)
            {
                if (!IsValid)
                    throw new System.InvalidOperationException($"Map '{gameObject.scene.name}' has no valid Deathmatch/warmup spawn points.");
                return _spawnPoints[Random.Range(0, _spawnPoints.Length)];
            }

            var points = team == LobbyTeam.Red ? _redTeamSpawns : _blueTeamSpawns;
            double totalWeight = 0;
            if (points != null)
                foreach (var point in points)
                    if (point != null && point.IsAvailable) totalWeight += point.Weight;
            if (totalWeight <= 0)
                throw new System.InvalidOperationException(
                    $"Map '{gameObject.scene.name}' has no enabled Team Deathmatch spawn points with positive weight for {team}.");

            double choice = Random.value * totalWeight;
            Transform lastAvailable = null;
            foreach (var point in points)
            {
                if (point == null || !point.IsAvailable) continue;
                lastAvailable = point.Point;
                choice -= point.Weight;
                if (choice < 0) return point.Point;
            }
            // Random.value includes 1, so the upper endpoint selects the last point.
            return lastAvailable;
        }

        public void ApplyEnvironment()
        {
            // The persistent scene owns RenderSettings; the light belongs to the loaded map.
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var light in root.GetComponentsInChildren<Light>(true))
                    if (light.type == LightType.Directional && light.enabled)
                    {
                        RenderSettings.sun = light;
                        return;
                    }
        }
    }
}

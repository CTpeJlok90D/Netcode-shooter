using Core.Lobby;
using UnityEngine;

namespace UI
{
    public static class TeamColors
    {
        private static readonly Color Red = new Color32(239, 83, 80, 255);
        private static readonly Color Blue = new Color32(66, 165, 245, 255);

        public static Color For(LobbyTeam team, Color neutral) => team switch
        {
            LobbyTeam.Red => Red,
            LobbyTeam.Blue => Blue,
            _ => neutral
        };
    }
}

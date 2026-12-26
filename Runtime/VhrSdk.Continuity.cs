using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;

namespace VhrGames.Sdk
{
    public static partial class VhrSdk
    {
        public static VhrGhosts Ghosts => new VhrGhosts(ContinuityApi(), _options);
        public static VhrSaveHistory SaveHistory => new VhrSaveHistory(ContinuityApi(), _options, Saves as VhrSavesService);

        private static VhrApiClient ContinuityApi()
        {
            if (_api == null || _options == null || !IsInitialized)
                throw new VhrSdkException("not_initialized", "Сначала инициализируйте VhrSdk.");
            return _api;
        }

        public static string InviteLobby(VhrLobby lobby)
        {
            ContinuityApi();
            if (lobby == null || !VhrLaunchLinks.ValidLobby(lobby.code) ||
                (!string.IsNullOrEmpty(lobby.gameId) && !VhrLaunchLinks.SameGame(_options.GameId, lobby.gameId)))
                throw new VhrSdkException("invalid_lobby", "Нужен код лобби текущей игры.");
            return VhrLaunchLinks.Page(_options.GameId) + "?lobby=" + Uri.EscapeDataString(lobby.code);
        }

        public static Task<VhrLobby> JoinInvitedLobbyAsync()
        {
            ContinuityApi();
            var code = VhrLaunchLinks.Lobby;
            if (string.IsNullOrEmpty(code))
                throw new VhrSdkException("no_invitation", "Нет действующего кода лобби.");
            return Lobby.JoinLobbyAsync(code);
        }
    }

    /// <summary>Reads only the launch fields the SDK recognises. URLs never include a game token.</summary>
    public static class VhrLaunchLinks
    {
        public static string Lobby => Read(Application.absoluteURL, "lobby");
        public static string Ghost => Read(Application.absoluteURL, "ghost");
        public static bool HasCheckpoint => !string.IsNullOrEmpty(Read(Application.absoluteURL, "checkpoint"));

        internal static bool ValidLobby(string code) =>
            !string.IsNullOrEmpty(code) && Regex.IsMatch(code, @"\A[A-Za-z0-9_-]{1,48}\z");
        internal static bool SameGame(string a, string b) =>
            Guid.TryParse(a, out var first) && Guid.TryParse(b, out var second) && first == second;

        internal static string Page(string gameId)
        {
            if (!Guid.TryParse(gameId, out var id) || id == Guid.Empty)
                throw new VhrSdkException("invalid_game", "Нужен ID игры VHR.");
            return "https://vhrgames.ru/game/" + id.ToString("D");
        }

        public static string Read(string url, string key)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
            var raw = key == "lobby" ? uri.Query : uri.Fragment;
            if (string.IsNullOrEmpty(raw)) return null;
            foreach (var part in raw.Substring(1).Split('&'))
            {
                if (!part.StartsWith(key + "=", StringComparison.Ordinal)) continue;
                var value = part.Substring(key.Length + 1);
                if (key == "lobby" && ValidLobby(value)) return value;
                if (key == "ghost" && Guid.TryParseExact(value, "D", out var id) && id != Guid.Empty) return id.ToString("D");
                if (key == "checkpoint" && Regex.IsMatch(value, @"\A[A-Za-z0-9_-]{24}\z")) return value;
            }
            return null;
        }
    }
}

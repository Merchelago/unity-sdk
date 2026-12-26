using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace VhrGames.Sdk
{
    /// <summary>Visual sample, in world units and degrees around the up axis.</summary>
    public readonly struct VhrGhostFrame
    {
        public readonly int Milliseconds;
        public readonly float X, Y, Z, Yaw;
        public VhrGhostFrame(int milliseconds, float x, float y, float z, float yaw)
        {
            Milliseconds = milliseconds;
            X = x; Y = y; Z = z; Yaw = yaw;
        }
    }

    /// <summary>Record at 10 Hz for up to 10 minutes. A run starts at t=0.</summary>
    public sealed class VhrGhostRecorder
    {
        internal const int Limit = 6001, BytesPerFrame = 18;
        private readonly List<VhrGhostFrame> _samples = new List<VhrGhostFrame>();
        public int Count => _samples.Count;

        public bool TryAdd(int milliseconds, float x, float y, float z, float yaw)
        {
            if (Count >= Limit || milliseconds > 600000 ||
                (Count == 0 ? milliseconds != 0 : milliseconds <= _samples[Count - 1].Milliseconds) ||
                !(Math.Abs(x) <= 2000000 && Math.Abs(y) <= 2000000 && Math.Abs(z) <= 2000000) ||
                float.IsNaN(yaw) || float.IsInfinity(yaw)) return false;
            _samples.Add(new VhrGhostFrame(milliseconds, x, y, z, (yaw % 360 + 360) % 360));
            return true;
        }

        public void Clear() => _samples.Clear();

        /// <summary>Inspect the local track without uploading or publishing it.</summary>
        public VhrGhostReplay Preview()
        {
            var frames = Encode();
            return new VhrGhostReplay(new VhrGhostInfo { durationMs = _samples[Count - 1].Milliseconds }, frames, false);
        }

        internal string Encode()
        {
            if (Count < 2) throw new VhrSdkException("incomplete_ghost", "Нужны минимум две точки.");
            using (var buffer = new MemoryStream(Count * BytesPerFrame))
            using (var writer = new BinaryWriter(buffer))
            {
                foreach (var s in _samples)
                {
                    writer.Write(s.Milliseconds);
                    writer.Write((int)Math.Round(s.X * 1000.0));
                    writer.Write((int)Math.Round(s.Y * 1000.0));
                    writer.Write((int)Math.Round(s.Z * 1000.0));
                    writer.Write((ushort)Math.Round(s.Yaw / 360.0 * 65535));
                }
                return Convert.ToBase64String(buffer.ToArray());
            }
        }
    }

    [Serializable]
    public sealed class VhrGhostInfo
    {
        public string id, track, board;
        public long score;
        public int durationMs;
    }

    /// <summary>A visual reference only. Never drive colliders or scoring from a downloaded run.</summary>
    public sealed class VhrGhostReplay
    {
        private readonly VhrGhostFrame[] _samples;
        public VhrGhostInfo Info { get; }
        public bool LowerIsBetter { get; }
        internal VhrGhostReplay(VhrGhostInfo info, string frames, bool ascending)
        {
            Info = info;
            LowerIsBetter = ascending;
            if (string.IsNullOrEmpty(frames) || frames.Length > 144024) throw Invalid();
            var bytes = Convert.FromBase64String(frames);
            var count = bytes.Length / VhrGhostRecorder.BytesPerFrame;
            if (count < 2 || count > VhrGhostRecorder.Limit || bytes.Length % VhrGhostRecorder.BytesPerFrame != 0) throw Invalid();
            _samples = new VhrGhostFrame[count];
            using (var reader = new BinaryReader(new MemoryStream(bytes)))
            {
                for (var i = 0; i < count; i++)
                {
                    var ms = reader.ReadInt32();
                    if ((i == 0 ? ms != 0 : ms <= _samples[i - 1].Milliseconds) || ms > 600000) throw Invalid();
                    _samples[i] = new VhrGhostFrame(ms, reader.ReadInt32() / 1000f,
                        reader.ReadInt32() / 1000f, reader.ReadInt32() / 1000f, reader.ReadUInt16() * (360f / 65535f));
                }
            }
            if (_samples[count - 1].Milliseconds != info.durationMs) throw Invalid();
        }

        private static VhrSdkException Invalid() => new VhrSdkException("invalid_ghost", "Некорректная запись прохождения.");

        public VhrGhostFrame Sample(int milliseconds)
        {
            if (milliseconds <= 0) return _samples[0];
            int lo = 0, hi = _samples.Length - 1;
            if (milliseconds >= _samples[hi].Milliseconds) return _samples[hi];
            while (hi > lo + 1)
            {
                var mid = (lo + hi) / 2;
                if (_samples[mid].Milliseconds <= milliseconds) lo = mid;
                else hi = mid;
            }
            var a = _samples[lo];
            var b = _samples[hi];
            var t = (milliseconds - a.Milliseconds) / (float)(b.Milliseconds - a.Milliseconds);
            var turn = (b.Yaw - a.Yaw + 540f) % 360f - 180f;
            return new VhrGhostFrame(milliseconds, a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y),
                a.Z + t * (b.Z - a.Z), (a.Yaw + t * turn + 360f) % 360f);
        }
    }

    public sealed class VhrGhosts
    {
        private readonly VhrApiClient _api;
        private readonly string _url, _game;
        internal VhrGhosts(VhrApiClient api, VhrSdkOptions options)
        {
            _api = api;
            _game = options.GameId;
            _url = options.GamesBaseUrl.TrimEnd('/') + "/api/sdk/ghosts";
        }

        [Serializable] private sealed class Upload { public string track, board, frames; public long score; public bool publish; }
        [Serializable] private sealed class Response { public string id, track, board, frames; public long score; public int durationMs; public bool ascending; }
        [Serializable] private sealed class ListDto { public VhrGhostInfo[] rows; }

        private static string Key(string id) => Guid.TryParse(id, out var guid) && guid != Guid.Empty
            ? guid.ToString("D") : throw new VhrSdkException("invalid_ghost", "Неверная ссылка на прохождение.");

        public Task<VhrGhostInfo> PublishAsync(string track, string board, long score, VhrGhostRecorder run,
            bool playerConsented, CancellationToken ct = default)
        {
            if (!playerConsented) throw new VhrSdkException("consent_required", "Игрок должен согласиться на публикацию.");
            if (!Regex.IsMatch(track ?? "", @"\A[a-z0-9][a-z0-9_.-]{0,47}\z") || run == null)
                throw new VhrSdkException("invalid_ghost", "Укажите трассу и запись.");
            return _api.SendAsync<VhrGhostInfo>("POST", _url, new Upload
            {
                track = track, board = board ?? "default", score = score, frames = run.Encode(), publish = true
            }, ct: ct);
        }

        public string Invite(string id) => VhrLaunchLinks.Page(_game) + "#ghost=" + Key(id);

        public async Task<VhrGhostInfo[]> MineAsync(CancellationToken ct = default) =>
            (await _api.SendAsync<ListDto>("GET", _url + "/mine", ct: ct))?.rows ?? Array.Empty<VhrGhostInfo>();

        public Task RevokeAsync(string id, CancellationToken ct = default) =>
            _api.SendRawAsync("DELETE", _url + "/" + Key(id), ct: ct);

        public Task<VhrGhostReplay> LoadAsync(string id, string expectedTrack, CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(expectedTrack)) throw new ArgumentException("Укажите текущую версию трассы.", nameof(expectedTrack));
            return LoadCoreAsync(id, expectedTrack, ct);
        }

        /// <summary>Read the invited run before choosing a level. Match Info.track to your own allowed tracks.</summary>
        public Task<VhrGhostReplay> OpenInvitationAsync(CancellationToken ct = default) =>
            LoadCoreAsync(VhrLaunchLinks.Ghost, null, ct);

        private async Task<VhrGhostReplay> LoadCoreAsync(string id, string expectedTrack, CancellationToken ct)
        {
            var data = await _api.SendAsync<Response>("GET", _url + "/" + Key(id), ct: ct);
            if (data == null || string.IsNullOrEmpty(data.track) || (expectedTrack != null && data.track != expectedTrack))
                throw new VhrSdkException("wrong_track", "Эта запись сделана на другой трассе или версии уровня.");
            return new VhrGhostReplay(new VhrGhostInfo { id = data.id, track = data.track, board = data.board,
                score = data.score, durationMs = data.durationMs }, data.frames, data.ascending);
        }
    }
}

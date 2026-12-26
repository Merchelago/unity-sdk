using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace VhrGames.Sdk
{
    [Serializable]
    public sealed class VhrSaveRevision
    {
        public long version;
        public int rawSize;
        public string savedAt;
    }

    public enum VhrConflictChoice { KeepCloud, KeepDevice }

    public sealed class VhrSaveConflict
    {
        public string Slot { get; internal set; }
        public string DeviceData { get; internal set; }
        public string CloudData { get; internal set; }
        public long CloudVersion { get; internal set; }
        public string UpdatedAt { get; internal set; }
        internal long Seq;
        internal VhrSavesService Owner;
        internal string User;
    }

    public sealed class VhrCheckpointLink
    {
        public string Url { get; internal set; }
        public string ExpiresAt { get; internal set; }
        public long Version { get; internal set; }
    }

    public sealed class VhrSaveHistory
    {
        private readonly VhrSavesService _service;
        private readonly VhrApiClient _api;
        private readonly string _url, _game;
        internal VhrSaveHistory(VhrApiClient api, VhrSdkOptions options, VhrSavesService service)
        {
            _service = service ?? throw new VhrSdkException("saves_disabled", "Требуется сервис облачных сохранений.");
            _api = api;
            _url = options.BridgeBaseUrl.TrimEnd('/') + "/api/";
            _game = options.GameId;
        }

        [Serializable] private sealed class History { public VhrSaveRevision[] versions; }
        [Serializable] private sealed class Save
        {
            public string slot, data, updatedAt;
            public long version;
            public VhrSaveLoadResult Read() => new VhrSaveLoadResult { Found = true, Slot = slot,
                Data = data, Version = version, UpdatedAt = updatedAt };
        }
        [Serializable] private sealed class VersionRequest { public long version; }
        [Serializable] private sealed class CodeRequest { public string code; }
        [Serializable] private sealed class Ticket { public string code, expiresAt; public long version; }

        private string Slot(string slot)
        {
            if (!VhrSavesService.TryNormalizeSlot(slot, out var key, out var error))
                throw new VhrSdkException("bad_slot", error);
            return _url + "saves/" + key;
        }

        public async Task<VhrSaveRevision[]> ListAsync(string slot, CancellationToken ct = default) =>
            (await _api.SendAsync<History>("GET", Slot(slot) + "/history", ct: ct))?.versions ?? Array.Empty<VhrSaveRevision>();

        public async Task<VhrSaveLoadResult> PreviewAsync(string slot, long revision, CancellationToken ct = default)
        {
            if (revision <= 0) throw new ArgumentOutOfRangeException(nameof(revision));
            var response = await _api.SendAsync<Save>("GET", Slot(slot) + "/history/" + revision, ct: ct);
            if (response == null || response.version != revision) throw new VhrSdkException("revision_missing", "Нет этой версии.");
            return response.Read();
        }

        public async Task<VhrSaveWriteResult> RestoreAsync(string slot, long revision, long expectedVersion,
            CancellationToken ct = default)
        {
            var owner = _service.ContinuityUser();
            var old = await PreviewAsync(slot, revision, ct);
            return await _service.ReplaceCheckedAsync(old.Slot, old.Data, expectedVersion, owner, ct);
        }

        public Task<VhrSaveConflict> InspectConflictAsync(string slot, string deviceData = null,
            CancellationToken ct = default) => _service.InspectChoiceAsync(slot, deviceData, ct);

        public Task<VhrSaveLoadResult> ResolveAsync(VhrSaveConflict conflict, VhrConflictChoice choice,
            CancellationToken ct = default) => _service.ApplyChoiceAsync(conflict, choice, ct);

        public async Task<VhrCheckpointLink> CreateCheckpointAsync(string slot, long currentVersion, CancellationToken ct = default)
        {
            if (currentVersion <= 0) throw new ArgumentOutOfRangeException(nameof(currentVersion));
            var page = VhrLaunchLinks.Page(_game);
            var ticket = await _api.SendAsync<Ticket>("POST", Slot(slot) + "/handoff",
                new VersionRequest { version = currentVersion }, ct: ct);
            return new VhrCheckpointLink { Url = page + "#checkpoint=" + ticket.code,
                ExpiresAt = ticket.expiresAt, Version = ticket.version };
        }

        public async Task<VhrSaveLoadResult> TakeCheckpointAsync(CancellationToken ct = default)
        {
            var code = VhrLaunchLinks.Read(Application.absoluteURL, "checkpoint");
            if (string.IsNullOrEmpty(code)) throw new VhrSdkException("checkpoint_missing", "Нет ссылки на сохранение.");
            var user = _service.ContinuityUser();
            var response = await _api.SendAsync<Save>("POST", _url + "save-handoffs/consume",
                new CodeRequest { code = code }, ct: ct);
            return await _service.AdoptCheckpointAsync(response.Read(), user, ct);
        }

        /// <summary>Validate the old format, convert in memory, validate the new format, then compare-and-swap.</summary>
        public async Task<VhrSaveWriteResult> MigrateAsync(string slot, long expectedVersion, int fromFormat,
            int toFormat, Func<string, int> readFormat, Func<string, string> convert,
            Func<string, bool> validate, CancellationToken ct = default)
        {
            var owner = _service.ContinuityUser();
            var historyUrl = Slot(slot) + "/history";
            // Verify that the backup-capable API is present before replacing a
            // legacy slot. A mixed rollout must not quietly skip the backup.
            var backup = await _api.SendAsync<History>("GET", historyUrl, ct: ct);
            if (backup?.versions == null) throw new VhrSdkException("history_unavailable", "Нет доступа к истории версий.");
            var source = await _api.SendAsync<Save>("GET", Slot(slot), ct: ct);
            if (source.version != expectedVersion) throw new VhrSdkException("version_conflict", "Сохранение уже изменилось.");
            var converted = ConvertChecked(source.data, fromFormat, toFormat, readFormat, convert, validate);
            return await _service.ReplaceCheckedAsync(source.slot, converted, expectedVersion, owner, ct);
        }

        public static string ConvertChecked(string source, int fromFormat, int toFormat, Func<string, int> readFormat,
            Func<string, string> convert, Func<string, bool> validate)
        {
            if (fromFormat < 0 || toFormat <= fromFormat || source == null || readFormat == null ||
                convert == null || validate == null || readFormat(source) != fromFormat)
                throw new VhrSdkException("wrong_save_format", "Исходный формат не совпадает.");
            var next = convert(source);
            if (string.IsNullOrEmpty(next) || Encoding.UTF8.GetByteCount(next) > VhrSavesService.MaxRawBytes ||
                readFormat(next) != toFormat || !validate(next))
                throw new VhrSdkException("invalid_migration", "Проверка преобразованного сохранения не пройдена.");
            return next;
        }
    }
}
